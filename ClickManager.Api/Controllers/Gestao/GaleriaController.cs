using System.Net;
using System.Text;
using Asp.Versioning;
using ClickManager.Api.Services;
using ClickManager.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClickManager.Api.Controllers.Gestao;

/// <summary>Consulta, remoção e compartilhamento da galeria (o envio fica na v2).</summary>
[ApiVersionNeutral]
[Route("api/galeria")]
public sealed class GaleriaController(IGaleriaService galeria) : ControladorAutenticado
{
    [HttpGet("{ensaioId:long}")]
    public async Task<ActionResult<IReadOnlyList<ImagemGaleriaResponse>>> Listar(long ensaioId, CancellationToken ct)
    {
        var imagens = await galeria.ListarAsync(FotografoId, ensaioId, ct);
        return Ok(imagens.Select(i => new ImagemGaleriaResponse
        {
            Id = i.Id,
            EnsaioId = i.EnsaioId,
            Url = UrlAbsoluta(i.Url),
            TextoAlt = i.TextoAlt,
            Ordem = i.Ordem,
            TamanhoBytes = i.TamanhoBytes,
        }).ToList());
    }

    [HttpDelete("imagens/{id:long}")]
    public async Task<IActionResult> Remover(long id, CancellationToken ct)
    {
        await galeria.RemoverAsync(FotografoId, id, ct);
        return NoContent();
    }

    [HttpGet("{ensaioId:long}/link")]
    public async Task<ActionResult<LinkGaleriaResponse>> Link(long ensaioId, CancellationToken ct)
    {
        var link = await galeria.GerarLinkAsync(FotografoId, ensaioId, ct);
        return Ok(new LinkGaleriaResponse { Url = UrlAbsoluta(link.Caminho), ExpiraEm = link.ExpiraEm });
    }
}

/// <summary>
/// Página aberta pelo cliente final a partir do link compartilhado. Não exige
/// conta: o acesso é autorizado pela assinatura do próprio endereço.
/// </summary>
[ApiController]
[ApiVersionNeutral]
[AllowAnonymous]
[Route("galeria/publica")]
public sealed class GaleriaPublicaController(IGaleriaService galeria) : ControllerBase
{
    [HttpGet("{ensaioId:long}")]
    public async Task<IActionResult> Abrir(
        long ensaioId, [FromQuery] long expira, [FromQuery] string? assinatura, CancellationToken ct)
    {
        var aberta = await galeria.AbrirPorLinkAsync(ensaioId, expira, assinatura ?? string.Empty, ct);

        if (aberta is null)
            return Pagina("Link indisponível",
                "<p class=\"aviso\">Este link expirou ou não é válido. Peça um novo ao seu fotógrafo.</p>",
                StatusCodes.Status404NotFound);

        var corpo = new StringBuilder();
        corpo.Append("<h1>").Append(WebUtility.HtmlEncode(aberta.Titulo)).Append("</h1>")
             .Append("<p class=\"autor\">Fotos por ").Append(WebUtility.HtmlEncode(aberta.Fotografo)).Append("</p>");

        if (aberta.Imagens.Count == 0)
            corpo.Append("<p class=\"aviso\">As fotos ainda estão sendo preparadas.</p>");

        corpo.Append("<div class=\"grade\">");
        foreach (var imagem in aberta.Imagens)
        {
            var url = WebUtility.HtmlEncode(imagem.Url);
            var alt = WebUtility.HtmlEncode(imagem.TextoAlt ?? aberta.Titulo);
            corpo.Append("<a href=\"").Append(url).Append("\" target=\"_blank\" rel=\"noopener\">")
                 .Append("<img loading=\"lazy\" src=\"").Append(url).Append("\" alt=\"").Append(alt).Append("\"></a>");
        }
        corpo.Append("</div>");

        return Pagina(aberta.Titulo, corpo.ToString(), StatusCodes.Status200OK);
    }

    private ContentResult Pagina(string titulo, string corpo, int status) => new()
    {
        StatusCode = status,
        ContentType = "text/html; charset=utf-8",
        Content = $$"""
            <!doctype html>
            <html lang="pt-BR"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="robots" content="noindex">
            <title>{{WebUtility.HtmlEncode(titulo)}} · Click Manager</title>
            <style>
              body{font-family:system-ui,sans-serif;margin:0;padding:24px;background:#F4F3FF;color:#1E1B2E}
              h1{margin:0 0 4px;font-size:1.6rem}.autor{margin:0 0 24px;color:#6B6880}
              .aviso{color:#6B6880}
              .grade{display:grid;grid-template-columns:repeat(auto-fill,minmax(220px,1fr));gap:12px}
              .grade img{width:100%;aspect-ratio:1;object-fit:cover;border-radius:12px;display:block}
            </style></head>
            <body>{{corpo}}</body></html>
            """,
    };
}
