using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Infra;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Services;

public interface IClienteService
{
    Task<IReadOnlyList<ClienteResponse>> ListarAsync(long fotografoId, CancellationToken ct);
    Task<ClienteResponse> CriarAsync(long fotografoId, CriarClienteRequest requisicao, CancellationToken ct);
    Task<ClienteResponse> AtualizarAsync(long fotografoId, long id, AtualizarClienteRequest requisicao, CancellationToken ct);
}

public sealed class ClienteService(AppDbContext contexto) : IClienteService
{
    public async Task<IReadOnlyList<ClienteResponse>> ListarAsync(long fotografoId, CancellationToken ct) =>
        await contexto.Clientes.AsNoTracking()
            .Where(c => c.FotografoId == fotografoId)
            .OrderBy(c => c.Nome)
            .Select(c => new ClienteResponse
            {
                Id = c.Id,
                Nome = c.Nome,
                Email = c.Email,
                Telefone = c.Telefone,
                TipoEnsaio = c.TipoEnsaio,
                Status = c.Status,
                AtualizadoEm = c.AtualizadoEm,
            })
            .ToListAsync(ct);

    public async Task<ClienteResponse> CriarAsync(
        long fotografoId, CriarClienteRequest requisicao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(requisicao);

        var email = Normalizar(requisicao.Email);
        await GarantirEmailLivreAsync(fotografoId, email, null, ct);

        var cliente = new Cliente(fotografoId, requisicao.Nome.Trim(), email,
                                  Normalizar(requisicao.Telefone), Normalizar(requisicao.TipoEnsaio));
        contexto.Clientes.Add(cliente);
        await contexto.SaveChangesAsync(ct);

        return ParaResposta(cliente);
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
                          Normalizar(requisicao.TipoEnsaio), requisicao.Status);
        await contexto.SaveChangesAsync(ct);

        return ParaResposta(cliente);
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

    private static ClienteResponse ParaResposta(Cliente c) => new()
    {
        Id = c.Id,
        Nome = c.Nome,
        Email = c.Email,
        Telefone = c.Telefone,
        TipoEnsaio = c.TipoEnsaio,
        Status = c.Status,
        AtualizadoEm = c.AtualizadoEm,
    };
}
