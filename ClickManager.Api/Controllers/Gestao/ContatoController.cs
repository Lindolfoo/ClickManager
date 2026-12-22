using Asp.Versioning;
using ClickManager.Api.Infra;
using ClickManager.Api.Services;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ClickManager.Api.Controllers.Gestao;

/// <summary>Formulário de interesse da página pública.</summary>
[ApiController]
[ApiVersionNeutral]
[AllowAnonymous]
[Route("api/contato")]
public sealed class ContatoController(IContatoService contato) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting(LimitesDeTaxa.Autenticacao)]
    public async Task<ActionResult<MensagemResponse>> Enviar([FromBody] ContatoRequest requisicao, CancellationToken ct)
    {
        await contato.RegistrarAsync(requisicao, ct);
        return Ok(new MensagemResponse
        {
            Message = "Recebemos seu contato! Em breve nossa equipe falará com você.",
        });
    }
}
