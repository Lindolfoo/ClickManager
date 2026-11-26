using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ClickManager.Api.Auth;
using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Infra;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Services;

public sealed record LinkAssinado(string Caminho, DateTimeOffset ExpiraEm);

public sealed record GaleriaPublica(string Titulo, string Fotografo, IReadOnlyList<ImagemGaleria> Imagens);

public interface IGaleriaService
{
    Task<IReadOnlyList<ImagemGaleria>> ListarAsync(long fotografoId, long ensaioId, CancellationToken ct);
    Task RemoverAsync(long fotografoId, long imagemId, CancellationToken ct);
    Task<LinkAssinado> GerarLinkAsync(long fotografoId, long ensaioId, CancellationToken ct);

    /// <summary>Galeria aberta por link público; null se a assinatura não confere ou expirou.</summary>
    Task<GaleriaPublica?> AbrirPorLinkAsync(long ensaioId, long expira, string assinatura, CancellationToken ct);
}

/// <summary>
/// Galeria de entrega. O link público é assinado com HMAC e expira no prazo
/// configurado no perfil do fotógrafo: quem recebe o endereço só vê aquele
/// ensaio, e só até a data de expiração.
/// </summary>
public sealed class GaleriaService(
    AppDbContext contexto, IArmazenamento armazenamento, OpcoesJwt opcoesJwt, TimeProvider relogio)
    : IGaleriaService
{
    public async Task<IReadOnlyList<ImagemGaleria>> ListarAsync(long fotografoId, long ensaioId, CancellationToken ct)
    {
        await GarantirEnsaioAsync(fotografoId, ensaioId, ct);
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

    public async Task<LinkAssinado> GerarLinkAsync(long fotografoId, long ensaioId, CancellationToken ct)
    {
        await GarantirEnsaioAsync(fotografoId, ensaioId, ct);

        var dias = await contexto.Fotografos
            .Where(f => f.Id == fotografoId)
            .Select(f => f.ExpiracaoGaleriaDias)
            .FirstAsync(ct);

        var expiraEm = relogio.GetUtcNow().AddDays(dias);
        var expira = expiraEm.ToUnixTimeSeconds();

        var caminho = string.Create(CultureInfo.InvariantCulture,
            $"/galeria/publica/{ensaioId}?expira={expira}&assinatura={Assinar(ensaioId, expira)}");

        return new LinkAssinado(caminho, DateTimeOffset.FromUnixTimeSeconds(expira));
    }

    public async Task<GaleriaPublica?> AbrirPorLinkAsync(
        long ensaioId, long expira, string assinatura, CancellationToken ct)
    {
        if (relogio.GetUtcNow().ToUnixTimeSeconds() > expira)
            return null;

        var esperada = Encoding.ASCII.GetBytes(Assinar(ensaioId, expira));
        var recebida = Encoding.ASCII.GetBytes(assinatura ?? string.Empty);

        // Comparação em tempo constante: não revela quantos caracteres conferem.
        if (!CryptographicOperations.FixedTimeEquals(esperada, recebida))
            return null;

        var ensaio = await contexto.Ensaios.AsNoTracking()
            .Where(e => e.Id == ensaioId)
            .Select(e => new { e.Titulo, e.FotografoId })
            .FirstOrDefaultAsync(ct);

        if (ensaio is null)
            return null;

        var fotografo = await contexto.Fotografos.AsNoTracking()
            .Where(f => f.Id == ensaio.FotografoId)
            .Select(f => f.Nome)
            .FirstAsync(ct);

        return new GaleriaPublica(ensaio.Titulo, fotografo, await Imagens(ensaioId).ToListAsync(ct));
    }

    private IQueryable<ImagemGaleria> Imagens(long ensaioId) =>
        contexto.ImagensGaleria.AsNoTracking()
            .Where(i => i.EnsaioId == ensaioId)
            .OrderBy(i => i.Ordem).ThenBy(i => i.Id);

    private async Task GarantirEnsaioAsync(long fotografoId, long ensaioId, CancellationToken ct)
    {
        if (!await contexto.Ensaios.AnyAsync(e => e.Id == ensaioId && e.FotografoId == fotografoId, ct))
            throw RegraNegocioException.NaoEncontrado("Ensaio");
    }

    /// <summary>Chave derivada da chave do token, com finalidade própria.</summary>
    private string Assinar(long ensaioId, long expira)
    {
        var chave = SHA256.HashData(Encoding.UTF8.GetBytes("galeria-publica:" + opcoesJwt.Chave));
        var dados = Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{ensaioId}:{expira}"));
        return Convert.ToHexString(HMACSHA256.HashData(chave, dados)).ToLowerInvariant();
    }
}
