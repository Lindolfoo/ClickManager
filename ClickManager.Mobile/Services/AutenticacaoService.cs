using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using ClickManager.Mobile.Storage;

namespace ClickManager.Mobile.Services;

public interface IAutenticacaoService
{
    Task<Resultado<LoginResponse>> EntrarAsync(string email, string senha);
    Task<bool> SessaoValidaAsync();
    Task SairAsync();
    FotografoResponse? FotografoAtual { get; }
    Task<FotografoResponse?> ObterFotografoAsync();
}

public sealed class AutenticacaoService : IAutenticacaoService
{
    private readonly IApiClient _api;
    private readonly ICofreToken _cofre;
    private readonly IBancoLocal _banco;

    public FotografoResponse? FotografoAtual { get; private set; }

    public AutenticacaoService(IApiClient api, ICofreToken cofre, IBancoLocal banco)
    {
        _api = api;
        _cofre = cofre;
        _banco = banco;
    }

    public async Task<Resultado<LoginResponse>> EntrarAsync(string email, string senha)
    {
        var requisicao = new LoginRequest { Email = email.Trim(), Senha = senha };

        var resultado = await _api.EnviarAsync<LoginRequest, LoginResponse>(
            "api/auth/login", requisicao);

        if (resultado is { Sucesso: true, Dados: not null })
        {
            await _cofre.GravarAsync(resultado.Dados.Token, resultado.Dados.ExpiraEm);
            FotografoAtual = resultado.Dados.Fotografo;
        }

        return resultado;
    }

    /// <summary>
    /// Verifica a sessão sem ida ao servidor: a expiração gravada no cofre é
    /// suficiente para decidir a rota inicial. A validação definitiva fica a
    /// cargo do servidor, que rejeita qualquer token adulterado.
    /// </summary>
    public async Task<bool> SessaoValidaAsync()
    {
        var token = await _cofre.ObterTokenAsync();
        if (string.IsNullOrWhiteSpace(token)) return false;

        var expiracao = await _cofre.ObterExpiracaoAsync();
        return expiracao is not null && expiracao > DateTimeOffset.UtcNow.AddMinutes(1);
    }

    /// <summary>
    /// Dados do fotógrafo da sessão. Depois de um reinício do aplicativo com
    /// sessão ainda válida, não houve acesso nesta execução, e os dados são
    /// buscados uma vez no servidor.
    /// </summary>
    public async Task<FotografoResponse?> ObterFotografoAsync()
    {
        if (FotografoAtual is not null) return FotografoAtual;

        var resultado = await _api.ObterAsync<FotografoResponse>("api/auth/me");
        if (resultado is { Sucesso: true, Dados: not null })
            FotografoAtual = resultado.Dados;

        return FotografoAtual;
    }

    public async Task SairAsync()
    {
        _cofre.Limpar();
        FotografoAtual = null;

        // O banco local é apagado para que nenhum dado permaneça no aparelho
        // após a saída — exigência de proteção de dados pessoais.
        await _banco.LimparTudoAsync();
        await Shell.Current.GoToAsync("//login");
    }
}
