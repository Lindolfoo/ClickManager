using ClickManager.Api.Auth;
using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Infra;
using ClickManager.Contracts.Requests;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Services;

public interface IPerfilService
{
    Task<Fotografo> AtualizarAsync(long fotografoId, AtualizarPerfilRequest requisicao, CancellationToken ct);
    Task<Fotografo> AlterarSenhaAsync(long fotografoId, AlterarSenhaRequest requisicao, CancellationToken ct);
}

public sealed class PerfilService(AppDbContext contexto) : IPerfilService
{
    public async Task<Fotografo> AtualizarAsync(
        long fotografoId, AtualizarPerfilRequest requisicao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(requisicao);

        var fotografo = await contexto.Fotografos.FirstOrDefaultAsync(f => f.Id == fotografoId, ct)
                        ?? throw RegraNegocioException.NaoEncontrado("Fotógrafo");

        fotografo.AtualizarPerfil(requisicao.Nome, requisicao.Instagram, requisicao.Bio);
        await contexto.SaveChangesAsync(ct);
        return fotografo;
    }

    public async Task<Fotografo> AlterarSenhaAsync(long fotografoId, AlterarSenhaRequest requisicao, CancellationToken ct)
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
        return fotografo;
    }
}
