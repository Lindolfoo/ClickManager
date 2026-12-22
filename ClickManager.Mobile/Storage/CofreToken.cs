namespace ClickManager.Mobile.Storage;

/// <summary>Guarda o token de acesso no cofre do sistema operacional.</summary>
/// <remarks>
/// O armazenamento seguro do .NET MAUI delega ao Keystore no Android e ao
/// Keychain no iOS. O token nunca é gravado em preferências comuns nem no
/// banco local, pois esses meios ficam legíveis em um aparelho comprometido.
/// </remarks>
public interface ICofreToken
{
    Task<string?> ObterTokenAsync();
    Task<DateTimeOffset?> ObterExpiracaoAsync();
    Task GravarAsync(string token, DateTimeOffset expiraEm);
    void Limpar();
}

public sealed class CofreToken : ICofreToken
{
    private const string ChaveToken     = "cm_token_acesso";
    private const string ChaveExpiracao = "cm_token_expiracao";

    public async Task<string?> ObterTokenAsync()
    {
        try
        {
            return await SecureStorage.Default.GetAsync(ChaveToken);
        }
        catch (Exception)
        {
            // Em aparelho sem bloqueio de tela o cofre pode falhar; tratar como
            // ausência de sessão é mais seguro do que deixar a exceção subir.
            return null;
        }
    }

    public async Task<DateTimeOffset?> ObterExpiracaoAsync()
    {
        var bruto = await SecureStorage.Default.GetAsync(ChaveExpiracao);
        return DateTimeOffset.TryParse(bruto, out var valor) ? valor : null;
    }

    public async Task GravarAsync(string token, DateTimeOffset expiraEm)
    {
        await SecureStorage.Default.SetAsync(ChaveToken, token);
        await SecureStorage.Default.SetAsync(ChaveExpiracao, expiraEm.ToString("O"));
    }

    public void Limpar()
    {
        SecureStorage.Default.Remove(ChaveToken);
        SecureStorage.Default.Remove(ChaveExpiracao);
    }
}
