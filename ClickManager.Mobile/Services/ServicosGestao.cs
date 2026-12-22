using ClickManager.Mobile.Storage;
using System.Globalization;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;

namespace ClickManager.Mobile.Services;

// ───────────────────────────────────────────────────────────── Contratos
public interface IContratoService
{
    Task<Resultado<List<ContratoResponse>>> ListarAsync();
    Task<Resultado<ContratoResponse>> GerarAsync(long ensaioId);
    Task<Resultado<object>> RegistrarAssinaturaAsync(long contratoId);
}

/// <summary>
/// Contratos exigem conexão: a assinatura é um fato jurídico registrado no
/// servidor, e não uma alteração que possa aguardar em fila no aparelho.
/// </summary>
public sealed class ContratoService(IApiClient api) : IContratoService
{
    public Task<Resultado<List<ContratoResponse>>> ListarAsync() =>
        api.ObterAsync<List<ContratoResponse>>("api/contratos");

    public Task<Resultado<ContratoResponse>> GerarAsync(long ensaioId) =>
        api.EnviarAsync<GerarContratoRequest, ContratoResponse>(
            "api/contratos", new GerarContratoRequest { EnsaioId = ensaioId });

    public Task<Resultado<object>> RegistrarAssinaturaAsync(long contratoId) =>
        api.ExecutarAsync(HttpMethod.Patch,
            string.Create(CultureInfo.InvariantCulture, $"api/contratos/{contratoId}/assinar"));
}

// ───────────────────────────────────────────────────────────── Portfólio
public interface IPortfolioService
{
    Task<Resultado<List<PortfolioImagemResponse>>> ListarAsync();
    Task<Resultado<object>> EnviarAsync(FileResult imagem, CancellationToken ct = default);
    Task<Resultado<object>> RemoverAsync(long imagemId);
}

public sealed class PortfolioService(IApiClient api) : IPortfolioService
{
    public Task<Resultado<List<PortfolioImagemResponse>>> ListarAsync() =>
        api.ObterAsync<List<PortfolioImagemResponse>>("api/portfolio");

    public async Task<Resultado<object>> EnviarAsync(FileResult imagem, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(imagem);
        await using var conteudo = await imagem.OpenReadAsync();
        return await api.EnviarArquivoAsync("api/portfolio/upload", conteudo, imagem.FileName, ct);
    }

    public Task<Resultado<object>> RemoverAsync(long imagemId) =>
        api.ExecutarAsync(HttpMethod.Delete,
            string.Create(CultureInfo.InvariantCulture, $"api/portfolio/{imagemId}"));
}

// ──────────────────────────────────────────────────────── Disponibilidade
public interface IDisponibilidadeService
{
    Task<Resultado<DisponibilidadeResponse>> ObterAsync();
    Task<Resultado<DisponibilidadeResponse>> SalvarAsync(IReadOnlyList<FaixaDisponibilidade> faixas);
}

public sealed class DisponibilidadeService(IApiClient api) : IDisponibilidadeService
{
    public Task<Resultado<DisponibilidadeResponse>> ObterAsync() =>
        api.ObterAsync<DisponibilidadeResponse>("api/disponibilidade");

    public Task<Resultado<DisponibilidadeResponse>> SalvarAsync(IReadOnlyList<FaixaDisponibilidade> faixas) =>
        api.AlterarAsync<AtualizarDisponibilidadeRequest, DisponibilidadeResponse>(
            "api/disponibilidade", new AtualizarDisponibilidadeRequest { Faixas = faixas });
}

// ───────────────────────────────────────────────────────────────── Perfil
public interface IPerfilService
{
    Task<Resultado<FotografoResponse>> ObterAsync();
    Task<Resultado<FotografoResponse>> AtualizarAsync(AtualizarPerfilRequest requisicao);
    Task<Resultado<LoginResponse>> AlterarSenhaAsync(AlterarSenhaRequest requisicao);
}

public sealed class PerfilService(IApiClient api, ICofreToken cofre) : IPerfilService
{
    public Task<Resultado<FotografoResponse>> ObterAsync() =>
        api.ObterAsync<FotografoResponse>("api/auth/me");

    public Task<Resultado<FotografoResponse>> AtualizarAsync(AtualizarPerfilRequest requisicao) =>
        api.AlterarAsync<AtualizarPerfilRequest, FotografoResponse>("api/auth/profile", requisicao);

    /// <summary>
    /// A troca encerra todas as sessões; guardar o token devolvido mantém
    /// conectado este aparelho.
    /// </summary>
    public async Task<Resultado<LoginResponse>> AlterarSenhaAsync(AlterarSenhaRequest requisicao)
    {
        var resultado = await api.AlterarAsync<AlterarSenhaRequest, LoginResponse>("api/auth/senha", requisicao);

        if (resultado is { Sucesso: true, Dados: not null })
            await cofre.GravarAsync(resultado.Dados.Token, resultado.Dados.ExpiraEm);

        return resultado;
    }
}

// ────────────────────────────────────────────────────────────────── Tema
public interface ITemaService
{
    AppTheme Atual { get; }
    void Aplicar(AppTheme tema);
    void Restaurar();
}

/// <summary>
/// Preferência de tema claro, escuro ou do sistema, como a chave do painel web.
/// Guardada em preferências comuns: não é dado pessoal nem sensível.
/// </summary>
public sealed class TemaService : ITemaService
{
    private const string Chave = "cm_tema";

    public AppTheme Atual =>
        Enum.TryParse<AppTheme>(Preferences.Default.Get(Chave, nameof(AppTheme.Unspecified)), out var t)
            ? t
            : AppTheme.Unspecified;

    public void Aplicar(AppTheme tema)
    {
        Preferences.Default.Set(Chave, tema.ToString());
        if (Application.Current is not null)
            Application.Current.UserAppTheme = tema;
    }

    public void Restaurar()
    {
        if (Application.Current is not null)
            Application.Current.UserAppTheme = Atual;
    }
}
