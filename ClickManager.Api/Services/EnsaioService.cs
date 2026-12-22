using ClickManager.Api.Data;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Responses;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace ClickManager.Api.Services;

public interface IEnsaioService
{
    Task<IReadOnlyList<EnsaioResponse>> ObterAgendaAsync(
        long fotografoId, DateOnly? de, DateOnly? ate, CancellationToken ct);

    Task<PaginaResponse<EnsaioResponse>> ObterAgendaPaginadaAsync(
        long fotografoId, DateOnly? de, DateOnly? ate,
        int pagina, int tamanho, CancellationToken ct);

    Task<EnsaioResponse?> ObterPorIdAsync(
        long fotografoId, long id, CancellationToken ct);
}

public sealed class EnsaioService(AppDbContext contexto) : IEnsaioService
{
    /// <summary>
    /// Consulta compilada para o caminho mais percorrido da aplicação. A
    /// compilação ocorre uma única vez, eliminando a tradução da árvore de
    /// expressão a cada chamada.
    /// </summary>
    private static readonly Func<AppDbContext, long, IAsyncEnumerable<EnsaioResponse>>
        ConsultaAgenda = EF.CompileAsyncQuery(
            (AppDbContext ctx, long fotografoId) =>
                ctx.Ensaios
                   .AsNoTracking()
                   .Where(e => e.FotografoId == fotografoId
                            && e.Status != StatusEnsaio.Cancelado)
                   .OrderBy(e => e.DataHora)
                   .Select(e => new EnsaioResponse
                   {
                       Id = e.Id,
                       Titulo = e.Titulo,
                       DataHora = e.DataHora,
                       DuracaoMinutos = e.DuracaoMinutos,
                       Local = e.Local,
                       Valor = e.Valor,
                       Status = e.Status,
                       ClienteId = e.ClienteId,
                       ClienteNome = e.Cliente.Nome,
                       ContratoNumero = e.Contrato!.Numero,
                       ContratoStatus = e.Contrato != null
                           ? (StatusContrato?)e.Contrato.Status
                           : null,
                       TotalPago = e.Pagamentos
                           .Where(p => p.Status == StatusPagamento.Pago)
                           .Sum(p => p.Valor),
                       AtualizadoEm = e.AtualizadoEm
                   }));

    /// <summary>
    /// Leitura da agenda. Três decisões sustentam o desempenho desta consulta:
    /// o rastreamento de mudanças é dispensado, porque nada é alterado aqui; a
    /// projeção ocorre no banco, de modo que só as colunas necessárias são
    /// materializadas; e o filtro por assinante é a primeira condição, servida
    /// pelo índice parcial descrito no capítulo do banco de dados.
    /// </summary>
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    /// <summary>
    /// Meia-noite de Brasília, em UTC: o filtro é um dia do calendário do
    /// fotógrafo, e o PostgreSQL só aceita instante em UTC para timestamptz.
    /// </summary>
    private static DateTimeOffset InicioDoDia(DateOnly dia) =>
        new(TimeZoneInfo.ConvertTimeToUtc(dia.ToDateTime(TimeOnly.MinValue), Brasilia));

    public async Task<IReadOnlyList<EnsaioResponse>> ObterAgendaAsync(
        long fotografoId, DateOnly? de, DateOnly? ate, CancellationToken ct)
    {
        // Sem recorte de datas, usa a consulta compilada.
        if (de is null && ate is null)
        {
            var compilada = new List<EnsaioResponse>();

            await foreach (var item in ConsultaAgenda(contexto, fotografoId)
                               .WithCancellation(ct))
            {
                compilada.Add(item);
            }

            return compilada;
        }

        var consulta = MontarConsultaBase(fotografoId);

        if (de is not null)
        {
            var inicio = InicioDoDia(de.Value);
            consulta = consulta.Where(e => e.DataHora >= inicio);
        }

        if (ate is not null)
        {
            var fim = InicioDoDia(ate.Value.AddDays(1));
            consulta = consulta.Where(e => e.DataHora < fim);
        }

        return await consulta
            .OrderBy(e => e.DataHora)
            .Select(ProjecaoResposta)
            .ToListAsync(ct);
    }

    public async Task<PaginaResponse<EnsaioResponse>> ObterAgendaPaginadaAsync(
        long fotografoId, DateOnly? de, DateOnly? ate,
        int pagina, int tamanho, CancellationToken ct)
    {
        var consulta = MontarConsultaBase(fotografoId);

        if (de is not null)
        {
            var inicio = InicioDoDia(de.Value);
            consulta = consulta.Where(e => e.DataHora >= inicio);
        }

        if (ate is not null)
        {
            var fim = InicioDoDia(ate.Value.AddDays(1));
            consulta = consulta.Where(e => e.DataHora < fim);
        }

        // A contagem é uma consulta à parte; evita materializar a coleção
        // inteira apenas para saber o seu tamanho.
        var total = await consulta.CountAsync(ct);

        var itens = await consulta
            .OrderBy(e => e.DataHora)
            .ThenBy(e => e.Id)          // desempate estável entre páginas
            .Skip((pagina - 1) * tamanho)
            .Take(tamanho)
            .Select(ProjecaoResposta)
            .ToListAsync(ct);

        return new PaginaResponse<EnsaioResponse>
        {
            Itens = itens,
            Paginacao = new PaginacaoResponse
            {
                Pagina = pagina,
                Tamanho = tamanho,
                Total = total,
                TotalPaginas = (int)Math.Ceiling(total / (double)tamanho)
            },
            SincronizadoEm = DateTimeOffset.UtcNow
        };
    }

    public async Task<EnsaioResponse?> ObterPorIdAsync(
        long fotografoId, long id, CancellationToken ct) =>
        await MontarConsultaBase(fotografoId)
            .Where(e => e.Id == id)
            .Select(ProjecaoResposta)
            .FirstOrDefaultAsync(ct);

    private IQueryable<Domain.Ensaio> MontarConsultaBase(long fotografoId) =>
        contexto.Ensaios
                .AsNoTracking()
                .Where(e => e.FotografoId == fotografoId);

    /// <summary>
    /// Projeção reutilizada pelas consultas. Declarada como expressão para que
    /// o provedor a traduza em SQL, em vez de executá-la em memória.
    /// </summary>
    private static System.Linq.Expressions.Expression<
        Func<Domain.Ensaio, EnsaioResponse>> ProjecaoResposta =>
        e => new EnsaioResponse
        {
            Id = e.Id,
            Titulo = e.Titulo,
            DataHora = e.DataHora,
            DuracaoMinutos = e.DuracaoMinutos,
            Local = e.Local,
            Valor = e.Valor,
            Status = e.Status,
            ClienteId = e.ClienteId,
            ClienteNome = e.Cliente.Nome,
            ContratoNumero = e.Contrato!.Numero,
            ContratoStatus = e.Contrato != null
                ? (StatusContrato?)e.Contrato.Status
                : null,
            TotalPago = e.Pagamentos
                .Where(p => p.Status == StatusPagamento.Pago)
                .Sum(p => p.Valor),
            AtualizadoEm = e.AtualizadoEm
        };
}

/// <summary>
/// Gera a etiqueta de validação condicional a partir do conteúdo devolvido.
/// Duas respostas iguais produzem a mesma etiqueta; qualquer alteração em um
/// registro muda o resumo e invalida o cache do cliente.
/// </summary>
public static class CalculadoraETag
{
    public static string Gerar(IReadOnlyList<EnsaioResponse> itens)
    {
        if (itens.Count == 0) return "\"vazio\"";

        var construtor = new StringBuilder();

        foreach (var item in itens)
        {
            construtor.Append(item.Id)
                      .Append(':')
                      .Append(item.AtualizadoEm.UtcTicks)
                      .Append(';');
        }

        var resumo = SHA256.HashData(Encoding.UTF8.GetBytes(construtor.ToString()));
        return $"\"{Convert.ToHexString(resumo)[..16]}\"";
    }
}
