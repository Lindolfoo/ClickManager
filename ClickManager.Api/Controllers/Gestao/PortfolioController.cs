using Asp.Versioning;
using ClickManager.Api.Domain;
using ClickManager.Api.Infra;
using ClickManager.Api.Services;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.AspNetCore.Mvc;

namespace ClickManager.Api.Controllers.Gestao;

[ApiVersionNeutral]
[Route("api/portfolio")]
public sealed class PortfolioController(IPortfolioService portfolio) : ControladorAutenticado
{
    private const long TamanhoMaximo = 20 * 1024 * 1024;

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PortfolioImagemResponse>>> Listar(CancellationToken ct)
    {
        var imagens = await portfolio.ListarAsync(FotografoId, ct);
        return Ok(imagens.Select(ParaResposta).ToList());
    }

    [HttpPost("upload")]
    [RequestSizeLimit(TamanhoMaximo)]
    public async Task<ActionResult<PortfolioImagemResponse>> Enviar(IFormFile arquivo, CancellationToken ct)
    {
        if (arquivo is null || arquivo.Length == 0)
            return Problem(detail: "Nenhum arquivo foi enviado.", statusCode: StatusCodes.Status400BadRequest);

        var extensao = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
        if (!Armazenamento.ExtensoesImagem.Contains(extensao))
            return Problem(detail: "Formato de imagem não aceito. Use JPG, PNG, HEIC ou WEBP.",
                           statusCode: StatusCodes.Status400BadRequest);

        await using var conteudo = arquivo.OpenReadStream();
        var imagem = await portfolio.AdicionarAsync(FotografoId, conteudo, extensao, ct);
        return Created(UrlAbsoluta(imagem.Url), ParaResposta(imagem));
    }

    [HttpPut("ordem")]
    public async Task<IActionResult> Reordenar(
        [FromBody] ReordenarPortfolioRequest requisicao, CancellationToken ct)
    {
        await portfolio.ReordenarAsync(FotografoId, requisicao.Ids, ct);
        return NoContent();
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Remover(long id, CancellationToken ct)
    {
        await portfolio.RemoverAsync(FotografoId, id, ct);
        return NoContent();
    }

    private PortfolioImagemResponse ParaResposta(ImagemPortfolio i) => new()
    {
        Id = i.Id,
        Url = UrlAbsoluta(i.Url),
        Ordem = i.Ordem,
    };
}
