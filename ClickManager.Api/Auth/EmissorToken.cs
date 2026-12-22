using ClickManager.Api.Domain;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ClickManager.Api.Auth;

/// <summary>Parâmetros de emissão e validação do token de acesso.</summary>
public sealed class OpcoesJwt
{
    public const string Secao = "Jwt";

    /// <summary>Chave simétrica HMAC-SHA256. Exige ao menos 32 caracteres.</summary>
    public string Chave { get; set; } = string.Empty;
    public string Emissor { get; set; } = "ClickManager.Api";
    public string Audiencia { get; set; } = "ClickManager.Clientes";
    public int ValidadeMinutos { get; set; } = 60 * 8;

    public SymmetricSecurityKey ObterChave()
    {
        if (string.IsNullOrWhiteSpace(Chave) || Chave.Length < 32)
            throw new InvalidOperationException(
                "Configure 'Jwt:Chave' com ao menos 32 caracteres (appsettings, variável de ambiente Jwt__Chave ou user-secrets).");

        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Chave));
    }
}

public interface IEmissorToken
{
    (string Token, DateTimeOffset ExpiraEm) Emitir(Fotografo fotografo);
}

/// <summary>
/// Emite o token de acesso. O identificador do fotógrafo vai na declaração
/// <c>sub</c>, que o middleware converte em <see cref="ClaimTypes.NameIdentifier"/> —
/// a mesma declaração lida pelos controladores.
/// </summary>
public sealed class EmissorToken(OpcoesJwt opcoes, TimeProvider relogio) : IEmissorToken
{
    private readonly JsonWebTokenHandler _manipulador = new();

    public (string Token, DateTimeOffset ExpiraEm) Emitir(Fotografo fotografo)
    {
        ArgumentNullException.ThrowIfNull(fotografo);

        var agora = relogio.GetUtcNow();
        var expiraEm = agora.AddMinutes(opcoes.ValidadeMinutos);

        var descritor = new SecurityTokenDescriptor
        {
            Issuer = opcoes.Emissor,
            Audience = opcoes.Audiencia,
            IssuedAt = agora.UtcDateTime,
            NotBefore = agora.UtcDateTime,
            Expires = expiraEm.UtcDateTime,
            SigningCredentials = new SigningCredentials(opcoes.ObterChave(), SecurityAlgorithms.HmacSha256),
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, fotografo.Id.ToString(CultureInfo.InvariantCulture)),
                new Claim(JwtRegisteredClaimNames.Email, fotografo.Email),
                new Claim(JwtRegisteredClaimNames.Name, fotografo.Nome),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
                new Claim(CarimboSessao.Declaracao, CarimboSessao.Calcular(fotografo.SenhaHash)),
            ]),
        };

        return (_manipulador.CreateToken(descritor), expiraEm);
    }
}
