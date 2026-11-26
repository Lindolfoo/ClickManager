namespace ClickManager.Api.Auth;

/// <summary>Verificação de senha contra o resumo BCrypt gravado no banco.</summary>
public static class Senhas
{
    /// <summary>
    /// Resumo malformado (dado legado ou corrompido) conta como senha que não
    /// confere, em vez de derrubar a requisição com erro interno.
    /// </summary>
    public static bool Confere(string senha, string resumo)
    {
        try
        {
            return BCrypt.Net.BCrypt.Verify(senha, resumo);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;
        }
    }
}
