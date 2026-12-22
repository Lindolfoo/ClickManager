using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Infra;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Services;

public interface IClienteService
{
    Task<IReadOnlyList<ClienteResponse>> ListarAsync(long fotografoId, CancellationToken ct);
    Task<ClienteResponse> CriarAsync(long fotografoId, CriarClienteRequest requisicao, CancellationToken ct);
    Task<ClienteResponse> AtualizarAsync(long fotografoId, long id, AtualizarClienteRequest requisicao, CancellationToken ct);
    Task ExcluirAsync(long fotografoId, long id, CancellationToken ct);
}

public sealed class ClienteService(AppDbContext contexto) : IClienteService
{
    public async Task<IReadOnlyList<ClienteResponse>> ListarAsync(long fotografoId, CancellationToken ct)
    {
        var clientes = await contexto.Clientes.AsNoTracking()
            .Where(c => c.FotografoId == fotografoId)
            .OrderBy(c => c.Nome)
            .ToListAsync(ct);

        // Data do ensaio mais recente de cada cliente, agrupada em memória:
        // a carteira de um fotógrafo é pequena e a consulta fica portátil.
        var ensaios = await contexto.Ensaios.AsNoTracking()
            .Where(e => e.FotografoId == fotografoId && e.Status != StatusEnsaio.Cancelado)
            .Select(e => new { e.ClienteId, e.DataHora })
            .ToListAsync(ct);

        var ultimo = ensaios.GroupBy(e => e.ClienteId)
                            .ToDictionary(g => g.Key, g => g.Max(e => e.DataHora));

        return clientes.Select(c => ParaResposta(c, ultimo.TryGetValue(c.Id, out var d) ? d : null)).ToList();
    }

    public async Task<ClienteResponse> CriarAsync(
        long fotografoId, CriarClienteRequest requisicao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(requisicao);

        var email = Normalizar(requisicao.Email);
        await GarantirEmailLivreAsync(fotografoId, email, null, ct);

        var cliente = new Cliente(fotografoId, requisicao.Nome.Trim(), email,
                                  Normalizar(requisicao.Telefone), Normalizar(requisicao.TipoEnsaio),
                                  Normalizar(requisicao.Observacoes));
        contexto.Clientes.Add(cliente);
        await contexto.SaveChangesAsync(ct);

        return ParaResposta(cliente, null);
    }

    public async Task<ClienteResponse> AtualizarAsync(
        long fotografoId, long id, AtualizarClienteRequest requisicao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(requisicao);

        var cliente = await contexto.Clientes
            .FirstOrDefaultAsync(c => c.Id == id && c.FotografoId == fotografoId, ct)
            ?? throw RegraNegocioException.NaoEncontrado("Cliente");

        var email = Normalizar(requisicao.Email);
        await GarantirEmailLivreAsync(fotografoId, email, id, ct);

        cliente.Atualizar(requisicao.Nome, email, Normalizar(requisicao.Telefone),
                          Normalizar(requisicao.TipoEnsaio), requisicao.Status,
                          Normalizar(requisicao.Observacoes));
        await contexto.SaveChangesAsync(ct);

        return ParaResposta(cliente, null);
    }

    /// <summary>
    /// Só exclui cliente sem ensaios: apagar em cascata levaria junto contratos
    /// e pagamentos. Quem tem histórico deve ser marcado como inativo.
    /// </summary>
    public async Task ExcluirAsync(long fotografoId, long id, CancellationToken ct)
    {
        var cliente = await contexto.Clientes
            .FirstOrDefaultAsync(c => c.Id == id && c.FotografoId == fotografoId, ct)
            ?? throw RegraNegocioException.NaoEncontrado("Cliente");

        if (await contexto.Ensaios.AnyAsync(e => e.ClienteId == id, ct))
            throw RegraNegocioException.Conflito(
                "Este cliente tem ensaios registrados e não pode ser excluído. Exclua os ensaios antes.");

        contexto.Clientes.Remove(cliente);
        await contexto.SaveChangesAsync(ct);
    }

    /// <summary>E-mail único por fotógrafo (restrição uq_clientes_email_por_fotografo).</summary>
    private async Task GarantirEmailLivreAsync(long fotografoId, string? email, long? ignorar, CancellationToken ct)
    {
        if (email is null) return;

        // A coluna é CITEXT, mas o parâmetro chega como texto comum: a
        // comparação precisa ignorar maiúsculas explicitamente.
        var normalizado = email.ToLowerInvariant();
        // ToLower() aqui é traduzido para lower() no SQL e não roda no .NET:
        // os alertas de cultura não se aplicam, e a sobrecarga com
        // StringComparison não tem tradução para o banco.
#pragma warning disable CA1304, CA1311, CA1862
        var emUso = await contexto.Clientes.AnyAsync(
            c => c.FotografoId == fotografoId && c.Email != null
              && c.Email.ToLower() == normalizado && c.Id != (ignorar ?? 0), ct);
#pragma warning restore CA1304, CA1311, CA1862

        if (emUso)
            throw RegraNegocioException.Conflito("Já existe um cliente cadastrado com este e-mail.");
    }

    private static string? Normalizar(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static ClienteResponse ParaResposta(Cliente c, DateTimeOffset? ultimoEnsaio) => new()
    {
        Observacoes = c.Observacoes,
        UltimoEnsaio = ultimoEnsaio,
        Id = c.Id,
        Nome = c.Nome,
        Email = c.Email,
        Telefone = c.Telefone,
        TipoEnsaio = c.TipoEnsaio,
        Status = c.Status,
        AtualizadoEm = c.AtualizadoEm,
    };
}
