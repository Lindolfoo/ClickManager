using Asp.Versioning;
using ClickManager.Api.Services;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.AspNetCore.Mvc;

namespace ClickManager.Api.Controllers.Gestao;

[ApiVersionNeutral]
[Route("api/clientes")]
public sealed class ClientesController(IClienteService clientes) : ControladorAutenticado
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ClienteResponse>>> Listar(CancellationToken ct) =>
        Ok(await clientes.ListarAsync(FotografoId, ct));

    [HttpPost]
    public async Task<ActionResult<ClienteResponse>> Criar(
        [FromBody] CriarClienteRequest requisicao, CancellationToken ct)
    {
        var cliente = await clientes.CriarAsync(FotografoId, requisicao, ct);
        return Created($"/api/clientes/{cliente.Id}", cliente);
    }

    [HttpPut("{id:long}")]
    public async Task<ActionResult<ClienteResponse>> Atualizar(
        long id, [FromBody] AtualizarClienteRequest requisicao, CancellationToken ct) =>
        Ok(await clientes.AtualizarAsync(FotografoId, id, requisicao, ct));

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Excluir(long id, CancellationToken ct)
    {
        await clientes.ExcluirAsync(FotografoId, id, ct);
        return NoContent();
    }
}
