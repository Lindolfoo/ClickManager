using Asp.Versioning;
using ClickManager.Api.Auth;
using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Infra;
using ClickManager.Api.Services;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Controllers.Auth;

/// <summary>
/// Acesso e conta do fotógrafo. Fica fora do versionamento: é o mesmo para o
/// painel web e para o aplicativo. As rotas sem sessão (login, cadastro e
/// recuperação de senha) têm limite de tentativas por endereço de origem.
/// </summary>
[ApiVersionNeutral]
[Route("api/auth")]
public sealed class AuthController(
    AppDbContext contexto, IEmissorToken emissor, IPerfilService perfil, IContaService conta)
    : ControladorAutenticado
{
    private const long TamanhoMaximoImagemPerfil = 2 * 1024 * 1024;

    /// <summary>
    /// Resumo válido usado quando o e-mail não existe, para que o tempo de
    /// resposta não revele quais contas estão cadastradas.
    /// </summary>
    private static readonly string ResumoFicticio =
        BCrypt.Net.BCrypt.HashPassword("senha-ficticia-para-tempo-constante", workFactor: 11);

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(LimitesDeTaxa.Autenticacao)]
    public async Task<ActionResult<LoginResponse>> Entrar(
        [FromBody] LoginRequest requisicao, CancellationToken ct)
    {
        var email = requisicao.Email.Trim().ToLowerInvariant();

#pragma warning disable CA1304, CA1311, CA1862 // traduzido para lower() no SQL
        var fotografo = await contexto.Fotografos
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Email.ToLower() == email, ct);
#pragma warning restore CA1304, CA1311, CA1862

        var senhaConfere = Senhas.Confere(requisicao.Senha, fotografo?.SenhaHash ?? ResumoFicticio);

        if (fotografo is null || !senhaConfere)
            // Mensagem única para e-mail inexistente e senha errada.
            return Problem(statusCode: StatusCodes.Status401Unauthorized,
                           title: "E-mail ou senha inválidos.",
                           detail: "E-mail ou senha inválidos.");

        return Ok(NovaSessao(fotografo));
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(LimitesDeTaxa.Autenticacao)]
    public async Task<ActionResult<FotografoResponse>> Registrar(
        [FromBody] RegistrarFotografoRequest requisicao, CancellationToken ct)
    {
        var fotografo = await conta.RegistrarAsync(requisicao, ct);
        return Created("/api/auth/me", ParaResposta(fotografo));
    }

    /// <summary>Responde sempre da mesma forma, exista ou não a conta.</summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting(LimitesDeTaxa.Autenticacao)]
    public async Task<ActionResult<MensagemResponse>> EsqueciSenha(
        [FromBody] EsqueciSenhaRequest requisicao, CancellationToken ct)
    {
        await conta.SolicitarRedefinicaoAsync(requisicao.Email, ct);
        return Ok(new MensagemResponse
        {
            Message = "Se houver uma conta com este e-mail, enviaremos um link para redefinir a senha.",
        });
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting(LimitesDeTaxa.Autenticacao)]
    public async Task<ActionResult<MensagemResponse>> RedefinirSenha(
        [FromBody] RedefinirSenhaRequest requisicao, CancellationToken ct)
    {
        await conta.RedefinirSenhaAsync(requisicao.Token, requisicao.NovaSenha, ct);
        return Ok(new MensagemResponse { Message = "Senha redefinida. Você já pode entrar com a nova senha." });
    }

    [HttpGet("me")]
    public async Task<ActionResult<FotografoResponse>> ObterAtual(CancellationToken ct) =>
        Ok(ParaResposta(await conta.ObterAsync(FotografoId, ct)));

    [HttpPut("profile")]
    public async Task<ActionResult<FotografoResponse>> AtualizarPerfil(
        [FromBody] AtualizarPerfilRequest requisicao, CancellationToken ct) =>
        Ok(ParaResposta(await perfil.AtualizarAsync(FotografoId, requisicao, ct)));

    [HttpPut("senha")]
    public async Task<ActionResult<LoginResponse>> AlterarSenha(
        [FromBody] AlterarSenhaRequest requisicao, CancellationToken ct)
    {
        // A troca encerra todas as sessões, inclusive esta: o token novo
        // mantém conectado só o aparelho que fez a troca.
        return Ok(NovaSessao(await perfil.AlterarSenhaAsync(FotografoId, requisicao, ct)));
    }

    /// <summary>Exclusão definitiva da conta e de todos os dados (LGPD).</summary>
    [HttpDelete("me")]
    public async Task<IActionResult> ExcluirConta([FromBody] ExcluirContaRequest requisicao, CancellationToken ct)
    {
        await conta.ExcluirAsync(FotografoId, requisicao.Senha, ct);
        return NoContent();
    }

    [HttpPost("foto")]
    [RequestSizeLimit(TamanhoMaximoImagemPerfil + 64 * 1024)]
    public async Task<ActionResult<FotografoResponse>> EnviarFoto(IFormFile arquivo, CancellationToken ct)
    {
        var extensao = ValidarImagem(arquivo);
        await using var conteudo = arquivo.OpenReadStream();
        return Ok(ParaResposta(await conta.DefinirFotoAsync(FotografoId, conteudo, extensao, ct)));
    }

    [HttpDelete("foto")]
    public async Task<ActionResult<FotografoResponse>> RemoverFoto(CancellationToken ct) =>
        Ok(ParaResposta(await conta.RemoverFotoAsync(FotografoId, ct)));

    [HttpPut("banner")]
    public async Task<ActionResult<FotografoResponse>> EscolherBanner(
        [FromBody] AlterarBannerRequest requisicao, CancellationToken ct) =>
        Ok(ParaResposta(await conta.EscolherBannerAsync(FotografoId, requisicao.Preset, ct)));

    [HttpPost("banner-imagem")]
    [RequestSizeLimit(TamanhoMaximoImagemPerfil + 64 * 1024)]
    public async Task<ActionResult<FotografoResponse>> EnviarBanner(IFormFile arquivo, CancellationToken ct)
    {
        var extensao = ValidarImagem(arquivo);
        await using var conteudo = arquivo.OpenReadStream();
        return Ok(ParaResposta(await conta.DefinirBannerImagemAsync(FotografoId, conteudo, extensao, ct)));
    }

    private LoginResponse NovaSessao(Fotografo fotografo)
    {
        var (token, expiraEm) = emissor.Emitir(fotografo);
        return new LoginResponse { Token = token, ExpiraEm = expiraEm, Fotografo = ParaResposta(fotografo) };
    }

    private static string ValidarImagem(IFormFile? arquivo)
    {
        if (arquivo is null || arquivo.Length == 0)
            throw new RegraNegocioException("Nenhum arquivo foi enviado.", StatusCodes.Status400BadRequest);

        if (arquivo.Length > TamanhoMaximoImagemPerfil)
            throw new RegraNegocioException("Imagem muito grande. Máximo de 2 MB.", StatusCodes.Status400BadRequest);

        var extensao = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
        if (!Armazenamento.ExtensoesImagem.Contains(extensao))
            throw new RegraNegocioException("Formato de imagem não aceito. Use JPG, PNG, HEIC ou WEBP.",
                                            StatusCodes.Status400BadRequest);
        return extensao;
    }
}
