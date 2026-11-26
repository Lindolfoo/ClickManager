using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace ClickManager.Api.Infra;

/// <summary>
/// Limite de tentativas nas rotas abertas (login, cadastro, recuperação de
/// senha e contato): dificulta adivinhação de senha e envio em massa.
/// </summary>
public static class LimitesDeTaxa
{
    public const string Autenticacao = "autenticacao";

    public static IServiceCollection AdicionarLimitesDeTaxa(
        this IServiceCollection servicos, IConfiguration configuracao)
    {
        var porMinuto = configuracao.GetValue("LimiteDeTaxa:TentativasPorMinuto", 10);

        servicos.AddRateLimiter(opcoes =>
        {
            opcoes.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            opcoes.AddPolicy(Autenticacao, contexto =>
                RateLimitPartition.GetFixedWindowLimiter(
                    contexto.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = porMinuto,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));

            opcoes.OnRejected = async (contexto, ct) =>
            {
                contexto.HttpContext.Response.Headers.RetryAfter = "60";
                await contexto.HttpContext.Response.WriteAsJsonAsync(new
                {
                    title = "Muitas tentativas.",
                    status = StatusCodes.Status429TooManyRequests,
                    detail = "Muitas tentativas em pouco tempo. Aguarde um minuto e tente de novo.",
                }, ct);
            };
        });

        return servicos;
    }
}
