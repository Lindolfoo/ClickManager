using Asp.Versioning;
using ClickManager.Api.Services;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.AspNetCore.Mvc;

namespace ClickManager.Api.Controllers.Gestao;

[ApiVersionNeutral]
[Route("api/pagamentos")]
public sealed class PagamentosController(IPagamentoService pagamentos) : ControladorAutenticado
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PagamentoResponse>>> Listar(CancellationToken ct) =>
        Ok(await pagamentos.ListarAsync(FotografoId, ct));

    /// <summary>201 no primeiro envio; 200 com o mesmo lançamento quando a chave se repete.</summary>
    [HttpPost]
    public async Task<ActionResult<PagamentoResponse>> Registrar(
        [FromBody] RegistrarPagamentoRequest requisicao, CancellationToken ct)
    {
        var (pagamento, criado) = await pagamentos.RegistrarAsync(FotografoId, requisicao, ct);
        return criado ? Created($"/api/pagamentos/{pagamento.Id}", pagamento) : Ok(pagamento);
    }

    /// <summary>Marca como recebido um pagamento registrado como pendente.</summary>
    [HttpPatch("{id:long}/confirmar")]
    public async Task<ActionResult<PagamentoResponse>> Confirmar(long id, CancellationToken ct) =>
        Ok(await pagamentos.ConfirmarAsync(FotografoId, id, ct));
}
