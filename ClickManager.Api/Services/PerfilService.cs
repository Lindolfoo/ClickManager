using ClickManager.Api.Auth;
using ClickManager.Api.Data;
using ClickManager.Api.Infra;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Services;

public interface IPerfilService
{
    Task<FotografoResponse> AtualizarAsync(long fotografoId, AtualizarPerfilRequest requisicao, CancellationToken ct);
    Task AlterarSenhaAsync(long fotografoId, AlterarSenhaRequest requisicao, CancellationToken ct);
}

public sealed class PerfilService(AppDbContext contexto) : IPerfilService
{
    public async Task<FotografoResponse> AtualizarAsync(
        long fotografoId, AtualizarPerfilRequest requisicao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(requisicao);

        var fotografo = await contexto.Fotografos.FirstOrDefaultAsync(f => f.Id == fotografoId, ct)
                        ?? throw RegraNegocioException.NaoEncontrado("Fotógrafo");

        fotografo.AtualizarPerfil(requisicao.Nome, requisicao.Instagram, requisicao.Bio);
        await contexto.SaveChangesAsync(ct);

        return new FotografoResponse
        {
            Id = fotografo.Id,
            Nome = fotografo.Nome,
            Email = fotografo.Email,
            Instagram = fotografo.Instagram,
            Bio = fotografo.Bio,
            PlanoAtivo = fotografo.PlanoAtivo,
        };
    }

    public async Task AlterarSenhaAsync(long fotografoId, AlterarSenhaRequest requisicao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(requisicao);

        var fotografo = await contexto.Fotografos.FirstOrDefaultAsync(f => f.Id == fotografoId, ct)
                        ?? throw RegraNegocioException.NaoEncontrado("Fotógrafo");

        if (!Senhas.Confere(requisicao.SenhaAtual, fotografo.SenhaHash))
            throw new RegraNegocioException("A senha atual não confere.");

        if (requisicao.NovaSenha == requisicao.SenhaAtual)
            throw new RegraNegocioException("A nova senha deve ser diferente da atual.");

        fotografo.TrocarSenha(BCrypt.Net.BCrypt.HashPassword(requisicao.NovaSenha, workFactor: 11));
        await contexto.SaveChangesAsync(ct);
    }
}
