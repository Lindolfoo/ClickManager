using System.Globalization;
using System.Security.Claims;
using ClickManager.Api.Domain;
using ClickManager.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClickManager.Api.Controllers;

/// <summary>
/// Base dos recursos do fotógrafo. O identificador do assinante vem sempre do
/// token, nunca da requisição: é o que impede alcançar dados de outra conta.
/// </summary>
[ApiController]
[Authorize]
public abstract class ControladorAutenticado : ControllerBase
{
    protected long FotografoId =>
        long.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!, CultureInfo.InvariantCulture);

    /// <summary>
    /// Endereço absoluto a partir do relativo gravado no banco. O host vem da
    /// própria requisição, de modo que o emulador (10.0.2.2) e um aparelho na
    /// rede local recebem endereços que conseguem abrir.
    /// </summary>
    /// <remarks>
    /// Verifica o esquema explicitamente: no Linux, Uri.TryCreate considera
    /// "/galerias/..." um caminho absoluto de arquivo (file://).
    /// </remarks>
    protected string UrlAbsoluta(string url) =>
        url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? url
            : $"{Request.Scheme}://{Request.Host}{url}";

    /// <summary>Dados públicos do fotógrafo, com endereços de imagem absolutos.</summary>
    protected FotografoResponse ParaResposta(Fotografo f)
    {
        ArgumentNullException.ThrowIfNull(f);
        return new FotografoResponse
        {
            Id = f.Id,
            Nome = f.Nome,
            Email = f.Email,
            Telefone = f.Telefone,
            Instagram = f.Instagram,
            Bio = f.Bio,
            PlanoAtivo = f.PlanoAtivo,
            FotoUrl = f.FotoUrl is null ? null : UrlAbsoluta(f.FotoUrl),
            BannerPreset = f.BannerPreset,
            BannerUrl = f.BannerUrl is null ? null : UrlAbsoluta(f.BannerUrl),
        };
    }
}
