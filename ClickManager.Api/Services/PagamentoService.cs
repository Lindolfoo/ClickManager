using System.Globalization;
using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Infra;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Services;

public interface IPagamentoService
{
    Task<IReadOnlyList<PagamentoResponse>> ListarAsync(long fotografoId, CancellationToken ct);

    /// <summary>Devolve o pagamento e se ele foi criado agora (false = repetição idempotente).</summary>
    Task<(PagamentoResponse Pagamento, bool Criado)> RegistrarAsync(
        long fotografoId, RegistrarPagamentoRequest requisicao, CancellationToken ct);

    Task<PagamentoResponse> ConfirmarAsync(long fotografoId, long pagamentoId, CancellationToken ct);
}

public sealed class PagamentoService(AppDbContext contexto) : IPagamentoService
{
    public async Task<IReadOnlyList<PagamentoResponse>> ListarAsync(long fotografoId, CancellationToken ct) =>
        await ListarTodosAsync(fotografoId, ct);

    /// <summary>
    /// A chave de idempotência é gerada no aparelho, no instante da ação. Se a
    /// fila de sincronização reenviar o mesmo lançamento, devolve-se o já
    /// gravado em vez de duplicar o valor — a mesma regra de sp_registrar_pagamento.
    /// </summary>
    public async Task<(PagamentoResponse Pagamento, bool Criado)> RegistrarAsync(
        long fotografoId, RegistrarPagamentoRequest requisicao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(requisicao);

        var existente = await BuscarPorChaveAsync(fotografoId, requisicao.ChaveIdempotencia, ct);
        if (existente is not null)
            return (existente, false);

        var ensaio = await contexto.Ensaios
            .Include(e => e.Pagamentos)
            .FirstOrDefaultAsync(e => e.Id == requisicao.EnsaioId && e.FotografoId == fotografoId, ct)
            ?? throw RegraNegocioException.NaoEncontrado("Ensaio");

        if (requisicao.Status is not (StatusPagamento.Pago or StatusPagamento.Pendente))
            throw new RegraNegocioException("Um lançamento é registrado como pago ou pendente.",
                                            StatusCodes.Status400BadRequest);

        if (requisicao.Valor > ensaio.SaldoDevedor)
            throw new RegraNegocioException(string.Create(CultureInfo.GetCultureInfo("pt-BR"),
                $"O valor excede o saldo devedor do ensaio, de R$ {ensaio.SaldoDevedor:N2}."));

        ensaio.RegistrarPagamento(new Pagamento(ensaio.Id, requisicao.Valor,
                                                requisicao.Metodo, requisicao.ChaveIdempotencia,
                                                requisicao.Status, requisicao.DataPagamento));

        try
        {
            await contexto.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Duas entregas simultâneas da mesma chave: a restrição única do
            // banco recusa a segunda, que devolve o lançamento da primeira.
            contexto.ChangeTracker.Clear();
            var gravado = await BuscarPorChaveAsync(fotografoId, requisicao.ChaveIdempotencia, ct);
            if (gravado is null) throw;
            return (gravado, false);
        }

        var criado = await BuscarPorChaveAsync(fotografoId, requisicao.ChaveIdempotencia, ct);
        return (criado!, true);
    }

    public async Task<PagamentoResponse> ConfirmarAsync(long fotografoId, long pagamentoId, CancellationToken ct)
    {
        var ensaio = await contexto.Ensaios
            .Include(e => e.Pagamentos)
            .FirstOrDefaultAsync(e => e.FotografoId == fotografoId
                                   && e.Pagamentos.Any(p => p.Id == pagamentoId), ct)
            ?? throw RegraNegocioException.NaoEncontrado("Pagamento");

        ensaio.ConfirmarPagamento(pagamentoId, DateOnly.FromDateTime(DateTime.UtcNow));
        await contexto.SaveChangesAsync(ct);

        return await Consulta(fotografoId).Where(p => p.Id == pagamentoId).Select(p => p.Resposta).FirstAsync(ct);
    }

    private Task<PagamentoResponse?> BuscarPorChaveAsync(long fotografoId, Guid chave, CancellationToken ct) =>
        Consulta(fotografoId)
            .Where(p => p.Chave == chave)
            .Select(p => p.Resposta)
            .FirstOrDefaultAsync(ct);

    private Task<List<PagamentoResponse>> ListarTodosAsync(long fotografoId, CancellationToken ct) =>
        Consulta(fotografoId)
            .OrderByDescending(p => p.DataPagamento)
            .ThenByDescending(p => p.Id)
            .Select(p => p.Resposta)
            .ToListAsync(ct);

    /// <summary>
    /// Junção explícita, e não SelectMany sobre a navegação: a forma aninhada
    /// exige APPLY, que o SQLite da suíte de testes não suporta.
    /// </summary>
    private IQueryable<LinhaPagamento> Consulta(long fotografoId) =>
        from p in contexto.Pagamentos.AsNoTracking()
        join e in contexto.Ensaios.AsNoTracking() on p.EnsaioId equals e.Id
        join c in contexto.Clientes.AsNoTracking() on e.ClienteId equals c.Id
        where e.FotografoId == fotografoId
        select new LinhaPagamento
        {
            Chave = p.ChaveIdempotencia,
            Id = p.Id,
            DataPagamento = p.DataPagamento,
            Resposta = new PagamentoResponse
            {
                Id = p.Id,
                EnsaioId = e.Id,
                EnsaioTitulo = e.Titulo,
                ClienteNome = c.Nome,
                Valor = p.Valor,
                Metodo = p.Metodo,
                Status = p.Status,
                DataPagamento = p.DataPagamento,
            },
        };

    /// <summary>Linha intermediária com inicializador de membros, que o EF traduz em filtro e ordenação.</summary>
    private sealed class LinhaPagamento
    {
        public Guid Chave { get; init; }
        public long Id { get; init; }
        public DateOnly? DataPagamento { get; init; }
        public required PagamentoResponse Resposta { get; init; }
    }
}
