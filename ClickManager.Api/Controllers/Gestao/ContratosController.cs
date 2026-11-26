using Asp.Versioning;
using ClickManager.Api.Services;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.AspNetCore.Mvc;

namespace ClickManager.Api.Controllers.Gestao;

[ApiVersionNeutral]
[Route("api/contratos")]
public sealed class ContratosController(IContratoService contratos) : ControladorAutenticado
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ContratoResponse>>> Listar(CancellationToken ct) =>
        Ok(await contratos.ListarAsync(FotografoId, ct));

    [HttpPost]
    public async Task<ActionResult<ContratoResponse>> Gerar(
        [FromBody] GerarContratoRequest requisicao, CancellationToken ct)
    {
        var contrato = await contratos.GerarAsync(FotografoId, requisicao.EnsaioId, requisicao.Conteudo, ct);
        return Created($"/api/contratos/{contrato.Id}", contrato);
    }

    [HttpPatch("{id:long}/assinar")]
    public async Task<IActionResult> Assinar(long id, CancellationToken ct)
    {
        await contratos.AssinarAsync(FotografoId, id, ct);
        return NoContent();
    }
}
