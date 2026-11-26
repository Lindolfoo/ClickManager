using Asp.Versioning;
using ClickManager.Api.Services;
using ClickManager.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using System.Security.Claims;

namespace ClickManager.Api.Controllers.V1;

/// <summary>
/// Versão 1 do recurso de ensaios. Mantida sem alteração de semântica porque o
/// painel web em produção depende dela. A evolução do contrato ocorre na v2.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/ensaios")]
// Rota sem versão: consumidores anteriores à política continuam atendidos pela v1.
[Route("api/ensaios")]
[Authorize]
public sealed class EnsaiosV1Controller(IEnsaioService ensaios) : ControllerBase
{
    // O identificador do assinante vem da declaração contida no token,
    // nunca da requisição: é o que impede alcançar dados de outra conta.
    private long FotografoId =>
        long.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Contrato v1: devolve a lista de ensaios diretamente na raiz da resposta.
    /// </summary>
    [HttpGet("agenda")]
    [OutputCache(PolicyName = "AgendaPorAssinante")]
    public async Task<ActionResult<IReadOnlyList<EnsaioResponse>>> ObterAgenda(
        [FromQuery] DateOnly? de,
        [FromQuery] DateOnly? ate,
        CancellationToken ct)
    {
        var agenda = await ensaios.ObterAgendaAsync(FotografoId, de, ate, ct);

        // Validação condicional: se a representação não mudou, o servidor
        // responde 304 e o corpo não trafega.
        var etag = CalculadoraETag.Gerar(agenda);

        if (Request.Headers.IfNoneMatch.Contains(etag))
            return StatusCode(StatusCodes.Status304NotModified);

        Response.Headers.ETag = etag;
        return Ok(agenda);
    }

    [HttpGet("{id:long}")]
    public async Task<ActionResult<EnsaioResponse>> ObterPorId(
        long id, CancellationToken ct)
    {
        var ensaio = await ensaios.ObterPorIdAsync(FotografoId, id, ct);
        return ensaio is null ? NotFound() : Ok(ensaio);
    }
}
