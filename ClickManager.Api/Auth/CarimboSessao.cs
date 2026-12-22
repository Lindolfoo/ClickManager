using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using ClickManager.Api.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Auth;

/// <summary>
/// Amarra o token à senha vigente. O token leva um resumo do hash da senha; a
/// cada requisição ele é comparado com o do banco. Trocar a senha, redefini-la
/// ou excluir a conta encerra na hora todas as sessões abertas, sem precisar
/// guardar uma lista de tokens revogados.
/// </summary>
public static class CarimboSessao
{
    public const string Declaracao = "carimbo";

    public static string Calcular(string senhaHash) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("sessao:" + senhaHash)))[..32];

    public static async Task ValidarAsync(TokenValidatedContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);

        var carimbo = contexto.Principal?.FindFirstValue(Declaracao);
        var identificador = contexto.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (carimbo is null ||
            !long.TryParse(identificador, NumberStyles.None, CultureInfo.InvariantCulture, out var fotografoId))
        {
            contexto.Fail("Sessão inválida.");
            return;
        }

        var banco = contexto.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var senhaHash = await banco.Fotografos.AsNoTracking()
            .Where(f => f.Id == fotografoId)
            .Select(f => f.SenhaHash)
            .FirstOrDefaultAsync(contexto.HttpContext.RequestAborted);

        if (senhaHash is null || Calcular(senhaHash) != carimbo)
            contexto.Fail("Sessão encerrada.");
    }
}
