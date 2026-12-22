using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Infra;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Services;

/// <summary>Escrita sobre a agenda: agendar, remarcar, cancelar e indicadores do painel.</summary>
public interface IAgendamentoService
{
    Task<long> AgendarAsync(long fotografoId, AgendarEnsaioRequest requisicao, CancellationToken ct);
    Task AlterarAsync(long fotografoId, long ensaioId, AgendarEnsaioRequest requisicao, CancellationToken ct);
    Task CancelarAsync(long fotografoId, CancelarEnsaioRequest requisicao, CancellationToken ct);
    Task<IndicadoresResponse> ObterIndicadoresAsync(long fotografoId, CancellationToken ct);
    Task AlterarStatusAsync(long fotografoId, long ensaioId, StatusEnsaio destino, CancellationToken ct);
    Task ExcluirAsync(long fotografoId, long ensaioId, CancellationToken ct);
}

public sealed class AgendamentoService(
    AppDbContext contexto, IContratoService contratos, IArmazenamento armazenamento)
    : IAgendamentoService
{
    /// <summary>
    /// Ensaio e contrato nascem juntos, na mesma transação — a mesma regra do
    /// procedimento sp_agendar_ensaio do banco (RF-07 e RF-08).
    /// </summary>
    public async Task<long> AgendarAsync(
        long fotografoId, AgendarEnsaioRequest requisicao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(requisicao);

        // O PostgreSQL só aceita instante em UTC para timestamptz; o aparelho
        // envia com o fuso local.
        var dataHora = requisicao.DataHora.ToUniversalTime();

        await GarantirClienteAsync(fotografoId, requisicao.ClienteId, ct);
        await GarantirSemConflitoAsync(fotografoId, dataHora, requisicao.DuracaoMinutos, null, ct);

        await using var transacao = await contexto.Database.BeginTransactionAsync(ct);

        var ensaio = new Ensaio(fotografoId, requisicao.ClienteId, requisicao.Titulo.Trim(),
                                dataHora, requisicao.DuracaoMinutos,
                                Normalizar(requisicao.Local), requisicao.Valor);
        contexto.Ensaios.Add(ensaio);
        await contexto.SaveChangesAsync(ct);

        contexto.Contratos.Add(new Contrato(ensaio.Id, await contratos.ProximoNumeroAsync(ct)));
        await contexto.SaveChangesAsync(ct);

        await transacao.CommitAsync(ct);
        return ensaio.Id;
    }

    public async Task AlterarAsync(
        long fotografoId, long ensaioId, AgendarEnsaioRequest requisicao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(requisicao);

        var ensaio = await contexto.Ensaios
            .Include(e => e.Pagamentos)
            .FirstOrDefaultAsync(e => e.Id == ensaioId && e.FotografoId == fotografoId, ct)
            ?? throw RegraNegocioException.NaoEncontrado("Ensaio");

        var dataHora = requisicao.DataHora.ToUniversalTime();

        if (requisicao.ClienteId != ensaio.ClienteId)
            await GarantirClienteAsync(fotografoId, requisicao.ClienteId, ct);

        await GarantirSemConflitoAsync(fotografoId, dataHora, requisicao.DuracaoMinutos, ensaioId, ct);

        ensaio.Alterar(requisicao.ClienteId, requisicao.Titulo, dataHora,
                       requisicao.DuracaoMinutos, Normalizar(requisicao.Local), requisicao.Valor);

        await contexto.SaveChangesAsync(ct);
    }

    public async Task CancelarAsync(
        long fotografoId, CancelarEnsaioRequest requisicao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(requisicao);

        var ensaio = await contexto.Ensaios
            .Include(e => e.Contrato)
            .FirstOrDefaultAsync(e => e.Id == requisicao.EnsaioId && e.FotografoId == fotografoId, ct)
            ?? throw RegraNegocioException.NaoEncontrado("Ensaio");

        ensaio.Cancelar(Normalizar(requisicao.Motivo));
        ensaio.Contrato?.CancelarSePendente();

        await contexto.SaveChangesAsync(ct);
    }

    public async Task AlterarStatusAsync(long fotografoId, long ensaioId, StatusEnsaio destino, CancellationToken ct)
    {
        var ensaio = await contexto.Ensaios
            .FirstOrDefaultAsync(e => e.Id == ensaioId && e.FotografoId == fotografoId, ct)
            ?? throw RegraNegocioException.NaoEncontrado("Ensaio");

        ensaio.AvancarPara(destino);
        await contexto.SaveChangesAsync(ct);
    }

    /// <summary>Exclusão definitiva, para agendamento criado por engano.</summary>
    public async Task ExcluirAsync(long fotografoId, long ensaioId, CancellationToken ct)
    {
        var ensaio = await contexto.Ensaios
            .Include(e => e.Contrato)
            .Include(e => e.Pagamentos)
            .FirstOrDefaultAsync(e => e.Id == ensaioId && e.FotografoId == fotografoId, ct)
            ?? throw RegraNegocioException.NaoEncontrado("Ensaio");

        ensaio.GarantirQuePodeSerExcluido();

        // Contrato, pagamentos pendentes e imagens saem em cascata.
        contexto.Ensaios.Remove(ensaio);
        await contexto.SaveChangesAsync(ct);

        armazenamento.RemoverPasta(Armazenamento.Galerias, ensaioId);
    }

    /// <summary>Mesmos números da visão vw_painel_indicadores do banco.</summary>
    public async Task<IndicadoresResponse> ObterIndicadoresAsync(long fotografoId, CancellationToken ct)
    {
        var agora = DateTimeOffset.UtcNow;

        var ensaios = contexto.Ensaios.AsNoTracking()
            .Where(e => e.FotografoId == fotografoId && e.Status != StatusEnsaio.Cancelado);

        var proximos = await ensaios.CountAsync(e => e.DataHora >= agora, ct);

        var clientesAtivos = await contexto.Clientes
            .CountAsync(c => c.FotografoId == fotografoId && c.Status == StatusCliente.Ativo, ct);

        // Valores e pagos por ensaio, somados aqui: o saldo negativo (pago a
        // maior) não pode abater o que outros clientes ainda devem.
        var financeiro = await ensaios
            .Select(e => new
            {
                e.Valor,
                Pago = e.Pagamentos.Where(p => p.Status == StatusPagamento.Pago).Sum(p => p.Valor),
            })
            .ToListAsync(ct);

        var recebidoTotal = await (
            from p in contexto.Pagamentos.AsNoTracking()
            join e in contexto.Ensaios.AsNoTracking() on p.EnsaioId equals e.Id
            where e.FotografoId == fotografoId && p.Status == StatusPagamento.Pago
            select p.Valor).ToListAsync(ct);

        var contratosPendentes = await ensaios
            .CountAsync(e => e.Contrato != null && e.Contrato.Status == StatusContrato.Pendente, ct);

        return new IndicadoresResponse
        {
            ProximosEnsaios = proximos,
            ClientesAtivos = clientesAtivos,
            TotalRecebido = recebidoTotal.Sum(),
            TotalPendente = financeiro.Sum(f => Math.Max(f.Valor - f.Pago, 0m)),
            ContratosPendentes = contratosPendentes,
        };
    }

    private async Task GarantirClienteAsync(long fotografoId, long clienteId, CancellationToken ct)
    {
        // Cliente de outro assinante responde como inexistente.
        var pertence = await contexto.Clientes
            .AnyAsync(c => c.Id == clienteId && c.FotografoId == fotografoId, ct);

        if (!pertence)
            throw RegraNegocioException.NaoEncontrado("Cliente");
    }

    /// <summary>
    /// Conflito de agenda, a mesma regra do procedimento do banco. A busca
    /// limita-se à janela que poderia sobrepor (a duração máxima é de um dia)
    /// e a sobreposição exata é verificada em memória.
    /// </summary>
    private async Task GarantirSemConflitoAsync(
        long fotografoId, DateTimeOffset inicio, int duracaoMinutos, long? ignorar, CancellationToken ct)
    {
        var fim = inicio.AddMinutes(duracaoMinutos);
        var limiteInferior = inicio.AddMinutes(-1440);

        var candidatos = await contexto.Ensaios.AsNoTracking()
            .Where(e => e.FotografoId == fotografoId
                     && e.Status != StatusEnsaio.Cancelado
                     && e.Id != (ignorar ?? 0)
                     && e.DataHora < fim
                     && e.DataHora > limiteInferior)
            .Select(e => new { e.Titulo, e.DataHora, e.DuracaoMinutos })
            .ToListAsync(ct);

        var conflito = candidatos.FirstOrDefault(c => c.DataHora.AddMinutes(c.DuracaoMinutos) > inicio);

        if (conflito is not null)
            throw RegraNegocioException.Conflito(
                $"Conflito de agenda: o horário coincide com \"{conflito.Titulo}\".");
    }

    private static string? Normalizar(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
