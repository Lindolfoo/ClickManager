using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClickManager.Contracts.Responses;
using ClickManager.Mobile.Storage;

namespace ClickManager.Mobile.Services;

/// <summary>Resultado de uma chamada à API, sem lançar exceção no caminho feliz.</summary>
#pragma warning disable CA1000 // fábricas estáticas são a forma idiomática deste tipo de resultado
public readonly record struct Resultado<T>(bool Sucesso, T? Dados, string? Erro, bool SemConexao)
{
    public static Resultado<T> Ok(T dados) => new(true, dados, null, false);
    public static Resultado<T> Falha(string erro) => new(false, default, erro, false);
    public static Resultado<T> Offline() => new(false, default, "Sem conexão com a internet.", true);
}
#pragma warning restore CA1000

public interface IApiClient
{
    Task<Resultado<T>> ObterAsync<T>(string recurso, CancellationToken ct = default);
    Task<Resultado<TResposta>> EnviarAsync<TCorpo, TResposta>(
        string recurso, TCorpo corpo, CancellationToken ct = default);

    Task<Resultado<object>> EnviarArquivoAsync(
        string recurso, Stream conteudo, string nomeArquivo, CancellationToken ct = default);

    /// <summary>Substituição completa de um recurso existente (PUT).</summary>
    Task<Resultado<TResposta>> AlterarAsync<TCorpo, TResposta>(
        string recurso, TCorpo corpo, CancellationToken ct = default);

    /// <summary>Ação sem corpo, como registrar assinatura (PATCH) ou remover (DELETE).</summary>
    Task<Resultado<object>> ExecutarAsync(
        HttpMethod metodo, string recurso, CancellationToken ct = default);
}

public sealed class ApiClient : IApiClient
{
    private readonly HttpClient _http;
    private readonly IConectividade _conectividade;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        // O servidor responde em UTC; as telas exibem o horário do aparelho.
        // Enumerações chegam como texto ("Pago"); números também são aceitos.
        Converters = { new DataHoraLocalConverter(), new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    public ApiClient(HttpClient http, IConectividade conectividade)
    {
        _http = http;
        _conectividade = conectividade;
    }

    public async Task<Resultado<T>> ObterAsync<T>(string recurso, CancellationToken ct = default)
    {
        if (!_conectividade.TemConexao)
            return Resultado<T>.Offline();

        try
        {
            var resposta = await _http.GetAsync(recurso, ct);
            return await InterpretarAsync<T>(resposta, ct);
        }
        catch (HttpRequestException)
        {
            return Resultado<T>.Offline();
        }
        catch (TaskCanceledException)
        {
            return Resultado<T>.Falha("A requisição demorou mais do que o esperado.");
        }
    }

    public async Task<Resultado<TResposta>> EnviarAsync<TCorpo, TResposta>(
        string recurso, TCorpo corpo, CancellationToken ct = default)
    {
        if (!_conectividade.TemConexao)
            return Resultado<TResposta>.Offline();

        try
        {
            var resposta = await _http.PostAsJsonAsync(recurso, corpo, Json, ct);
            return await InterpretarAsync<TResposta>(resposta, ct);
        }
        catch (HttpRequestException)
        {
            return Resultado<TResposta>.Offline();
        }
    }

    public async Task<Resultado<TResposta>> AlterarAsync<TCorpo, TResposta>(
        string recurso, TCorpo corpo, CancellationToken ct = default)
    {
        if (!_conectividade.TemConexao)
            return Resultado<TResposta>.Offline();

        try
        {
            var resposta = await _http.PutAsJsonAsync(recurso, corpo, Json, ct);
            return await InterpretarAsync<TResposta>(resposta, ct);
        }
        catch (HttpRequestException)
        {
            return Resultado<TResposta>.Offline();
        }
    }

    public async Task<Resultado<object>> ExecutarAsync(
        HttpMethod metodo, string recurso, CancellationToken ct = default)
    {
        if (!_conectividade.TemConexao)
            return Resultado<object>.Offline();

        try
        {
            using var requisicao = new HttpRequestMessage(metodo, recurso);
            using var resposta = await _http.SendAsync(requisicao, ct);
            return await InterpretarAsync<object>(resposta, ct);
        }
        catch (HttpRequestException)
        {
            return Resultado<object>.Offline();
        }
    }

    /// <summary>
    /// Envio de arquivo em formulário multipartes. Diferentemente das demais
    /// escritas, não há fila local: o volume de uma imagem não cabe na
    /// política de retenção do aparelho (Quadro 22), e a tela informa que o
    /// envio exige conexão.
    /// </summary>
    public async Task<Resultado<object>> EnviarArquivoAsync(
        string recurso, Stream conteudo, string nomeArquivo, CancellationToken ct = default)
    {
        if (!_conectividade.TemConexao)
            return Resultado<object>.Offline();

        try
        {
            using var formulario = new MultipartFormDataContent();
            using var arquivo = new StreamContent(conteudo);
            formulario.Add(arquivo, "arquivo", nomeArquivo);

            using var resposta = await _http.PostAsync(recurso, formulario, ct);

            if (resposta.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                var espera = resposta.Headers.RetryAfter?.Delta?.TotalSeconds ?? 30;
                return Resultado<object>.Falha(
                    $"O servidor está ocupado. Tente de novo em {espera:0} segundos.");
            }

            return resposta.IsSuccessStatusCode
                ? Resultado<object>.Ok(new object())
                : await InterpretarAsync<object>(resposta, ct);
        }
        catch (HttpRequestException)
        {
            return Resultado<object>.Offline();
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return Resultado<object>.Falha("O envio demorou mais do que o esperado.");
        }
    }

    private static async Task<Resultado<T>> InterpretarAsync<T>(
        HttpResponseMessage resposta, CancellationToken ct)
    {
        if (resposta.IsSuccessStatusCode)
        {
            // Ações como remover e assinar respondem 204, sem corpo: para quem
            // não espera dados, isso é sucesso, e não "resposta vazia".
            if (resposta.StatusCode == HttpStatusCode.NoContent ||
                resposta.Content.Headers.ContentLength == 0)
            {
                return typeof(T) == typeof(object)
                    ? Resultado<T>.Ok((T)new object())
                    : Resultado<T>.Falha("A resposta do servidor veio vazia.");
            }

            var dados = await resposta.Content.ReadFromJsonAsync<T>(Json, ct);
            return dados is null
                ? Resultado<T>.Falha("A resposta do servidor veio vazia.")
                : Resultado<T>.Ok(dados);
        }

        // O token expirou: a sessão é encerrada pelo manipulador de mensagens.
        if (resposta.StatusCode == HttpStatusCode.Unauthorized)
            return Resultado<T>.Falha("Sessão expirada.");

        // A API padroniza erros no formato ProblemDetails. Respostas sem corpo
        // (limite de tamanho, proxy) não podem derrubar a tela.
        try
        {
            var erro = await resposta.Content.ReadFromJsonAsync<ErroResponse>(Json, ct);
            return Resultado<T>.Falha(erro?.Detalhe ?? erro?.Titulo ?? "Erro inesperado.");
        }
        catch (JsonException)
        {
            return Resultado<T>.Falha($"Erro inesperado ({(int)resposta.StatusCode}).");
        }
    }
}

/// <summary>Injeta o token em toda requisição e reage à expiração da sessão.</summary>
public sealed class TokenHandler : DelegatingHandler
{
    private readonly ICofreToken _cofre;

    public TokenHandler(ICofreToken cofre) => _cofre = cofre;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = await _cofre.ObterTokenAsync();

        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var resposta = await base.SendAsync(request, cancellationToken);

        if (resposta.StatusCode == HttpStatusCode.Unauthorized)
        {
            _cofre.Limpar();
            await MainThread.InvokeOnMainThreadAsync(() =>
                Shell.Current.GoToAsync("//login"));
        }

        return resposta;
    }
}

public interface IConectividade { bool TemConexao { get; } }

public sealed class ConectividadeAdapter : IConectividade
{
    public bool TemConexao =>
        Connectivity.Current.NetworkAccess == NetworkAccess.Internet;
}

/// <summary>
/// Converte para o fuso do aparelho todo instante lido da API. Sem isso, um
/// ensaio às 14h em Sorocaba apareceria às 17h, que é o mesmo instante em UTC.
/// </summary>
internal sealed class DataHoraLocalConverter : System.Text.Json.Serialization.JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(
        ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetDateTimeOffset().ToLocalTime();

    public override void Write(
        Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value);
    }
}
