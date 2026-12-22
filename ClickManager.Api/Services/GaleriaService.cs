using System.Security.Cryptography;
using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Infra;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Services;

/// <summary>Link vigente da galeria; Token nulo quando não há link ativo.</summary>
public sealed record LinkGaleria(string? Token, DateTimeOffset? ExpiraEm)
{
    public bool Ativo => Token is not null;
}

public sealed record GaleriaPublica(
    string Titulo, DateTimeOffset DataHora, string? Local,
    string Fotografo, string? Instagram, IReadOnlyList<ImagemGaleria> Imagens);

public interface IGaleriaService
{
    Task<IReadOnlyList<ImagemGaleria>> ListarAsync(long fotografoId, long ensaioId, CancellationToken ct);
    Task RemoverAsync(long fotografoId, long imagemId, CancellationToken ct);

    Task<LinkGaleria> ObterLinkAsync(long fotografoId, long ensaioId, CancellationToken ct);

    /// <summary>Devolve o link vigente ou cria um; com <paramref name="regenerar"/>, sempre cria (o anterior para de valer).</summary>
    Task<LinkGaleria> GerarLinkAsync(long fotografoId, long ensaioId, bool regenerar, CancellationToken ct);
    Task RevogarLinkAsync(long fotografoId, long ensaioId, CancellationToken ct);

    /// <summary>Galeria aberta pelo link público; null se o token não existe ou venceu.</summary>
    Task<GaleriaPublica?> AbrirPorTokenAsync(string token, CancellationToken ct);
}

/// <summary>
/// Galeria de entrega. O link público carrega um token aleatório de 256 bits,
/// revogável a qualquer momento e válido pelo prazo do perfil do fotógrafo.
/// Quem tem o link vê apenas as fotos daquele ensaio.
/// </summary>
public sealed class GaleriaService(AppDbContext contexto, IArmazenamento armazenamento, TimeProvider relogio)
    : IGaleriaService
{
    public async Task<IReadOnlyList<ImagemGaleria>> ListarAsync(long fotografoId, long ensaioId, CancellationToken ct)
    {
        await ObterEnsaioAsync(fotografoId, ensaioId, ct);
        return await Imagens(ensaioId).ToListAsync(ct);
    }

    public async Task RemoverAsync(long fotografoId, long imagemId, CancellationToken ct)
    {
        var imagem = await (from i in contexto.ImagensGaleria
                            join e in contexto.Ensaios on i.EnsaioId equals e.Id
                            where i.Id == imagemId && e.FotografoId == fotografoId
                            select i).FirstOrDefaultAsync(ct)
                     ?? throw RegraNegocioException.NaoEncontrado("Imagem");

        contexto.ImagensGaleria.Remove(imagem);
        await contexto.SaveChangesAsync(ct);

        armazenamento.Remover(Armazenamento.Galerias, imagem.EnsaioId, imagem.NomeArquivo);
    }

    public async Task<LinkGaleria> ObterLinkAsync(long fotografoId, long ensaioId, CancellationToken ct)
    {
        var ensaio = await ObterEnsaioAsync(fotografoId, ensaioId, ct);
        return Vigente(ensaio);
    }

    public async Task<LinkGaleria> GerarLinkAsync(long fotografoId, long ensaioId, bool regenerar, CancellationToken ct)
    {
        var ensaio = await ObterEnsaioAsync(fotografoId, ensaioId, ct);

        var atual = Vigente(ensaio);
        if (atual.Ativo && !regenerar)
            return atual;

        var dias = await contexto.Fotografos
            .Where(f => f.Id == fotografoId)
            .Select(f => f.ExpiracaoGaleriaDias)
            .FirstAsync(ct);

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

        ensaio.DefinirLinkGaleria(token, relogio.GetUtcNow().AddDays(dias));
        await contexto.SaveChangesAsync(ct);

        return Vigente(ensaio);
    }

    public async Task RevogarLinkAsync(long fotografoId, long ensaioId, CancellationToken ct)
    {
        var ensaio = await ObterEnsaioAsync(fotografoId, ensaioId, ct);
        ensaio.RevogarLinkGaleria();
        await contexto.SaveChangesAsync(ct);
    }

    public async Task<GaleriaPublica?> AbrirPorTokenAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 64)
            return null;

        var agora = relogio.GetUtcNow();

        var ensaio = await contexto.Ensaios.AsNoTracking()
            .Where(e => e.GaleriaToken == token)
            .Select(e => new { e.Id, e.Titulo, e.DataHora, e.Local, e.FotografoId, e.GaleriaTokenExpiraEm })
            .FirstOrDefaultAsync(ct);

        if (ensaio is null || ensaio.GaleriaTokenExpiraEm is null || ensaio.GaleriaTokenExpiraEm < agora)
            return null;

        var fotografo = await contexto.Fotografos.AsNoTracking()
            .Where(f => f.Id == ensaio.FotografoId)
            .Select(f => new { f.Nome, f.Instagram })
            .FirstAsync(ct);

        return new GaleriaPublica(ensaio.Titulo, ensaio.DataHora, ensaio.Local,
                                  fotografo.Nome, fotografo.Instagram,
                                  await Imagens(ensaio.Id).ToListAsync(ct));
    }

    private LinkGaleria Vigente(Ensaio ensaio) =>
        ensaio.GaleriaToken is not null && ensaio.GaleriaTokenExpiraEm > relogio.GetUtcNow()
            ? new LinkGaleria(ensaio.GaleriaToken, ensaio.GaleriaTokenExpiraEm)
            : new LinkGaleria(null, null);

    private IQueryable<ImagemGaleria> Imagens(long ensaioId) =>
        contexto.ImagensGaleria.AsNoTracking()
            .Where(i => i.EnsaioId == ensaioId)
            .OrderBy(i => i.Ordem).ThenBy(i => i.Id);

    private async Task<Ensaio> ObterEnsaioAsync(long fotografoId, long ensaioId, CancellationToken ct) =>
        await contexto.Ensaios.FirstOrDefaultAsync(e => e.Id == ensaioId && e.FotografoId == fotografoId, ct)
        ?? throw RegraNegocioException.NaoEncontrado("Ensaio");
}
