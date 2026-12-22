using Asp.Versioning;
using ClickManager.Api.Services;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.AspNetCore.Mvc;

namespace ClickManager.Api.Controllers.Gestao;

/// <summary>
/// Escrita sobre ensaios e indicadores do painel. Fica fora do versionamento
/// porque não altera a forma das respostas de leitura (v1 e v2).
/// </summary>
[ApiVersionNeutral]
[Route("api/ensaios")]
public sealed class EnsaiosGestaoController(
    IAgendamentoService agendamento, IEnsaioService ensaios) : ControladorAutenticado
{
    [HttpPost]
    public async Task<ActionResult<EnsaioResponse>> Agendar(
        [FromBody] AgendarEnsaioRequest requisicao, CancellationToken ct)
    {
        var id = await agendamento.AgendarAsync(FotografoId, requisicao, ct);
        var criado = await ensaios.ObterPorIdAsync(FotografoId, id, ct);
        return Created($"/api/v2/ensaios/{id}", criado);
    }

    [HttpPut("{id:long}")]
    public async Task<ActionResult<EnsaioResponse>> Alterar(
        long id, [FromBody] AgendarEnsaioRequest requisicao, CancellationToken ct)
    {
        await agendamento.AlterarAsync(FotografoId, id, requisicao, ct);
        return Ok(await ensaios.ObterPorIdAsync(FotografoId, id, ct));
    }

    [HttpPost("cancelar")]
    public async Task<IActionResult> Cancelar([FromBody] CancelarEnsaioRequest requisicao, CancellationToken ct)
    {
        await agendamento.CancelarAsync(FotografoId, requisicao, ct);
        return NoContent();
    }

    /// <summary>Avança o ciclo de vida: Confirmado, Realizado ou Entregue.</summary>
    [HttpPost("{id:long}/status")]
    public async Task<ActionResult<EnsaioResponse>> AlterarStatus(
        long id, [FromBody] AlterarStatusEnsaioRequest requisicao, CancellationToken ct)
    {
        await agendamento.AlterarStatusAsync(FotografoId, id, requisicao.Status, ct);
        return Ok(await ensaios.ObterPorIdAsync(FotografoId, id, ct));
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Excluir(long id, CancellationToken ct)
    {
        await agendamento.ExcluirAsync(FotografoId, id, ct);
        return NoContent();
    }

    [HttpGet("indicadores")]
    public async Task<ActionResult<IndicadoresResponse>> Indicadores(CancellationToken ct) =>
        Ok(await agendamento.ObterIndicadoresAsync(FotografoId, ct));
}
