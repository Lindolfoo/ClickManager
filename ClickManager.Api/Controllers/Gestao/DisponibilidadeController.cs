using Asp.Versioning;
using ClickManager.Api.Services;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.AspNetCore.Mvc;

namespace ClickManager.Api.Controllers.Gestao;

[ApiVersionNeutral]
[Route("api/disponibilidade")]
public sealed class DisponibilidadeController(IDisponibilidadeService disponibilidade) : ControladorAutenticado
{
    [HttpGet]
    public async Task<ActionResult<DisponibilidadeResponse>> Obter(CancellationToken ct) =>
        Ok(await disponibilidade.ObterAsync(FotografoId, ct));

    [HttpPut]
    public async Task<ActionResult<DisponibilidadeResponse>> Substituir(
        [FromBody] AtualizarDisponibilidadeRequest requisicao, CancellationToken ct) =>
        Ok(await disponibilidade.SubstituirAsync(FotografoId, requisicao.Faixas, ct));
}
