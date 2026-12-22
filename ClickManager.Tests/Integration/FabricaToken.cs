using ClickManager.Api.Auth;

namespace ClickManager.Tests.Integration;

/// <summary>
/// Emite tokens com a mesma chave que <see cref="FabricaDeTestes"/> instala no
/// ambiente de teste. Reaproveita o emissor da própria API, para que o token
/// de teste tenha exatamente o formato do token de produção.
/// </summary>
internal static class FabricaToken
{
    public static readonly OpcoesJwt Opcoes = new()
    {
        Chave = "chave-exclusiva-do-ambiente-de-testes-0123456789",
        Emissor = "ClickManager.Testes",
        Audiencia = "ClickManager.Testes",
        ValidadeMinutos = 30,
    };

    private static readonly EmissorToken Emissor = new(Opcoes, TimeProvider.System);

    public static string Emitir(long fotografoId) =>
        Emissor.Emitir(fotografoId, "teste@clickmanager.local", "Fotógrafo de Teste").Token;
}
