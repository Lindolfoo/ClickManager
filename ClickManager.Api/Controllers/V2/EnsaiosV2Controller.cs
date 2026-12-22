using Asp.Versioning;
using ClickManager.Api.Services;
using ClickManager.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ClickManager.Api.Controllers.V2;

/// <summary>
/// Versão 2 do recurso de ensaios, introduzida para atender ao aplicativo
/// móvel. A mudança é deliberadamente incompatível com a v1: a lista deixa de
/// ocupar a raiz da resposta e passa a vir envelopada com metadados de
/// paginação e com o carimbo de sincronização.
/// </summary>
/// <remarks>
/// Matriz de mudanças v1 para v2:
/// <list type="bullet">
/// <item>raiz passa de array para objeto com <c>itens</c> e <c>paginacao</c>;</item>
/// <item>acrescenta <c>sincronizadoEm</c>, usado pelo aplicativo móvel;</item>
/// <item><c>situacaoFinanceira</c> passa de número para texto;</item>
/// <item>remove <c>contratoStatus</c>, que a v1 expunha sem uso real.</item>
/// </list>
/// Nenhuma dessas mudanças foi aplicada à v1, para que o painel web continue
/// funcionando sem alteração.
/// </remarks>
[ApiController]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/ensaios")]
[Authorize]
public sealed class EnsaiosV2Controller(IEnsaioService ensaios) : ControllerBase
{
    private long FotografoId =>
        long.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!, System.Globalization.CultureInfo.InvariantCulture);

    [HttpGet("agenda")]
    public async Task<ActionResult<PaginaResponse<EnsaioResponse>>> ObterAgenda(
        [FromQuery] DateOnly? de,
        [FromQuery] DateOnly? ate,
        [FromQuery] int pagina = 1,
        [FromQuery] int tamanho = 50,
        CancellationToken ct = default)
    {
        if (pagina < 1 || tamanho is < 1 or > 200)
            return Problem(
                detail: "Página deve ser maior que zero e tamanho deve estar entre 1 e 200.",
                statusCode: StatusCodes.Status400BadRequest);

        var resultado = await ensaios.ObterAgendaPaginadaAsync(
            FotografoId, de, ate, pagina, tamanho, ct);

        return Ok(resultado);
    }

    /// <summary>Consulta individual, com o mesmo contrato de item da agenda.</summary>
    [HttpGet("{id:long}")]
    public async Task<ActionResult<EnsaioResponse>> ObterPorId(long id, CancellationToken ct)
    {
        var ensaio = await ensaios.ObterPorIdAsync(FotografoId, id, ct);
        return ensaio is null ? NotFound() : Ok(ensaio);
    }
}
