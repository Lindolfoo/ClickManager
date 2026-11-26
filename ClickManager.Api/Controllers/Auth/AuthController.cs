using System.Globalization;
using System.Security.Claims;
using Asp.Versioning;
using ClickManager.Api.Auth;
using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Services;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Controllers.Auth;

/// <summary>
/// Autenticação do fotógrafo. Fica fora do versionamento: o login é o mesmo
/// para o painel web (v1) e para o aplicativo (v2).
/// </summary>
[ApiController]
[ApiVersionNeutral]
[Route("api/auth")]
public sealed class AuthController(AppDbContext contexto, IEmissorToken emissor, IPerfilService perfil) : ControllerBase
{
    /// <summary>
    /// Resumo válido usado quando o e-mail não existe, para que o tempo de
    /// resposta não revele quais contas estão cadastradas.
    /// </summary>
    private static readonly string ResumoFicticio =
        BCrypt.Net.BCrypt.HashPassword("senha-ficticia-para-tempo-constante", workFactor: 11);

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Entrar(
        [FromBody] LoginRequest requisicao, CancellationToken ct)
    {
        var email = requisicao.Email.Trim();

        var fotografo = await contexto.Fotografos
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Email == email, ct);

        var senhaConfere = Senhas.Confere(requisicao.Senha, fotografo?.SenhaHash ?? ResumoFicticio);

        if (fotografo is null || !senhaConfere)
            // Mensagem única para e-mail inexistente e senha errada.
            return Problem(statusCode: StatusCodes.Status401Unauthorized,
                           title: "E-mail ou senha inválidos.");

        var (token, expiraEm) = emissor.Emitir(fotografo.Id, fotografo.Email, fotografo.Nome);

        return Ok(new LoginResponse
        {
            Token = token,
            ExpiraEm = expiraEm,
            Fotografo = ParaResposta(fotografo),
        });
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<FotografoResponse>> ObterAtual(CancellationToken ct)
    {
        var id = IdDoToken();

        var fotografo = await contexto.Fotografos
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == id, ct);

        return fotografo is null ? Unauthorized() : Ok(ParaResposta(fotografo));
    }

    [HttpPut("profile")]
    [Authorize]
    public async Task<ActionResult<FotografoResponse>> AtualizarPerfil(
        [FromBody] AtualizarPerfilRequest requisicao, CancellationToken ct) =>
        Ok(await perfil.AtualizarAsync(IdDoToken(), requisicao, ct));

    [HttpPut("senha")]
    [Authorize]
    public async Task<IActionResult> AlterarSenha([FromBody] AlterarSenhaRequest requisicao, CancellationToken ct)
    {
        await perfil.AlterarSenhaAsync(IdDoToken(), requisicao, ct);
        return NoContent();
    }

    private long IdDoToken() =>
        long.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!, CultureInfo.InvariantCulture);

    private static FotografoResponse ParaResposta(Fotografo f) => new()
    {
        Id = f.Id,
        Nome = f.Nome,
        Email = f.Email,
        Instagram = f.Instagram,
        Bio = f.Bio,
        PlanoAtivo = f.PlanoAtivo,
    };
}
