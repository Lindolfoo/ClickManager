using Asp.Versioning;
using ClickManager.Api.Infra;
using ClickManager.Api.Services;
using ClickManager.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClickManager.Api.Controllers.Gestao;

/// <summary>Consulta, remoção e compartilhamento da galeria (o envio fica na v2).</summary>
[ApiVersionNeutral]
[Route("api/galeria")]
public sealed class GaleriaController(IGaleriaService galeria, OpcoesApp app) : ControladorAutenticado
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

    /// <summary>Situação do link público, sem criar um novo.</summary>
    [HttpGet("{ensaioId:long}/link")]
    public async Task<ActionResult<LinkGaleriaResponse>> ObterLink(long ensaioId, CancellationToken ct) =>
        Ok(ParaResposta(await galeria.ObterLinkAsync(FotografoId, ensaioId, ct)));

    /// <summary>Devolve o link vigente ou cria um; com regenerar=true, sempre cria outro.</summary>
    [HttpPost("{ensaioId:long}/link")]
    public async Task<ActionResult<LinkGaleriaResponse>> GerarLink(
        long ensaioId, [FromQuery] bool regenerar, CancellationToken ct) =>
        Ok(ParaResposta(await galeria.GerarLinkAsync(FotografoId, ensaioId, regenerar, ct)));

    [HttpDelete("{ensaioId:long}/link")]
    public async Task<IActionResult> RevogarLink(long ensaioId, CancellationToken ct)
    {
        await galeria.RevogarLinkAsync(FotografoId, ensaioId, ct);
        return NoContent();
    }

    private LinkGaleriaResponse ParaResposta(LinkGaleria link) => new()
    {
        Ativo = link.Ativo,
        Url = link.Ativo
            ? $"{app.UrlPainel.TrimEnd('/')}/galeria-publica.html?token={Uri.EscapeDataString(link.Token!)}"
            : null,
        ExpiraEm = link.ExpiraEm,
    };
}

/// <summary>
/// Dados da galeria aberta pelo cliente final (página galeria-publica.html do
/// painel). Não exige conta: o acesso é autorizado pelo token do link.
/// </summary>
[ApiController]
[ApiVersionNeutral]
[AllowAnonymous]
[Route("api/galeria-publica")]
public sealed class GaleriaPublicaController(IGaleriaService galeria) : ControllerBase
{
    [HttpGet("{token}")]
    public async Task<ActionResult<GaleriaPublicaResponse>> Abrir(string token, CancellationToken ct)
    {
        var aberta = await galeria.AbrirPorTokenAsync(token, ct);

        if (aberta is null)
            return Problem(statusCode: StatusCodes.Status404NotFound,
                           title: "Galeria indisponível.",
                           detail: "Este link expirou ou não é válido. Peça um novo ao seu fotógrafo.");

        return Ok(new GaleriaPublicaResponse
        {
            Titulo = aberta.Titulo,
            DataHora = aberta.DataHora,
            Local = aberta.Local,
            Fotografo = new FotografoPublicoResponse { Nome = aberta.Fotografo, Instagram = aberta.Instagram },
            Imagens = aberta.Imagens
                .Select(i => new ImagemPublicaResponse { Url = $"{Request.Scheme}://{Request.Host}{i.Url}" })
                .ToList(),
        });
    }
}
