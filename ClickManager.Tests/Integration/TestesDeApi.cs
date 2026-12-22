using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Xunit;

namespace ClickManager.Tests.Integration;

/// <summary>Conta recém-criada, com o cliente HTTP já autenticado como ela.</summary>
public sealed record Conta(HttpClient Http, long Id, string Email);

/// <summary>Atalhos para montar a massa de cada teste, sempre em conta própria.</summary>
public abstract class TestesDeApi(FabricaDeTestes fabrica) : IClassFixture<FabricaDeTestes>
{
    protected const string Senha = "senhaforte123";

    // Imagem PNG de 1x1 pixel.
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private static int _dia;

    protected FabricaDeTestes Fabrica { get; } = fabrica;

    protected HttpClient Anonimo() => Fabrica.CriarClienteSemRedirecionamento();

    protected async Task<Conta> NovaContaAsync()
    {
        var email = $"{Guid.NewGuid():N}@exemplo.local";
        var http = Anonimo();
        var resposta = await http.PostAsJsonAsync("/api/auth/register", new RegistrarFotografoRequest
        {
            Nome = "Fotógrafa de Teste", Email = email, Senha = Senha,
        }, Json.Opcoes);
        var fotografo = await LerAsync<FotografoResponse>(resposta, HttpStatusCode.Created);

        http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", FabricaToken.Emitir(fotografo.Id));
        return new Conta(http, fotografo.Id, email);
    }

    protected static async Task<T> LerAsync<T>(HttpResponseMessage resposta, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        Assert.True(esperado == resposta.StatusCode,
            $"Esperado {esperado}, veio {resposta.StatusCode}: {await resposta.Content.ReadAsStringAsync()}");
        return (await resposta.Content.ReadFromJsonAsync<T>(Json.Opcoes))!;
    }

    protected static async Task<T> ObterAsync<T>(HttpClient http, string rota) =>
        await LerAsync<T>(await http.GetAsync(rota));

    protected static async Task<ClienteResponse> CriarClienteAsync(HttpClient http, string nome = "Ana Souza") =>
        await LerAsync<ClienteResponse>(
            await http.PostAsJsonAsync("/api/clientes", new CriarClienteRequest { Nome = nome }), HttpStatusCode.Created);

    /// <summary>Agenda sempre em dia diferente, para nunca esbarrar no conflito de horário.</summary>
    protected static async Task<EnsaioResponse> AgendarAsync(HttpClient http, long clienteId, decimal valor = 1000m) =>
        await LerAsync<EnsaioResponse>(
            await http.PostAsJsonAsync("/api/ensaios", NovoEnsaio(clienteId, valor)), HttpStatusCode.Created);

    protected static AgendarEnsaioRequest NovoEnsaio(long clienteId, decimal valor = 1000m) => new()
    {
        ClienteId = clienteId,
        Titulo = "Ensaio de teste",
        DataHora = DateTimeOffset.UtcNow.AddDays(30 + Interlocked.Increment(ref _dia)),
        DuracaoMinutos = 60,
        Valor = valor,
    };

    protected static async Task<EnsaioResponse> NovoEnsaioCompletoAsync(HttpClient http) =>
        await AgendarAsync(http, (await CriarClienteAsync(http)).Id);

    protected static RegistrarPagamentoRequest NovoPagamento(
        long ensaioId, decimal valor = 100m, StatusPagamento status = StatusPagamento.Pago) => new()
    {
        EnsaioId = ensaioId, Valor = valor, Metodo = MetodoPagamento.Pix,
        ChaveIdempotencia = Guid.NewGuid(), Status = status,
    };

    protected static async Task<PagamentoResponse> PagarAsync(
        HttpClient http, long ensaioId, StatusPagamento status = StatusPagamento.Pago) =>
        await LerAsync<PagamentoResponse>(
            await http.PostAsJsonAsync("/api/pagamentos", NovoPagamento(ensaioId, status: status), Json.Opcoes),
            HttpStatusCode.Created);

    protected static async Task<ContratoResponse> ContratoDoEnsaioAsync(HttpClient http, long ensaioId) =>
        (await ObterAsync<List<ContratoResponse>>(http, "/api/contratos")).Single(c => c.EnsaioId == ensaioId);

    protected static async Task<HttpResponseMessage> EnviarAsync(
        HttpClient http, string rota, string nome = "foto.png", byte[]? conteudo = null)
    {
        using var formulario = new MultipartFormDataContent();
        using var arquivo = new ByteArrayContent(conteudo ?? Png);
        arquivo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        formulario.Add(arquivo, "arquivo", nome);
        return await http.PostAsync(rota, formulario);
    }

    /// <summary>Envia e espera a fila em segundo plano publicar a imagem na galeria.</summary>
    protected static async Task<ImagemGaleriaResponse> ImagemNaGaleriaAsync(HttpClient http, long ensaioId)
    {
        var antes = (await ObterAsync<List<ImagemGaleriaResponse>>(http, $"/api/galeria/{ensaioId}")).Select(i => i.Id).ToHashSet();
        var envio = await EnviarAsync(http, $"/api/v2/ensaios/{ensaioId}/imagens");
        Assert.Equal(HttpStatusCode.Accepted, envio.StatusCode);

        for (var tentativa = 0; tentativa < 100; tentativa++)
        {
            var nova = (await ObterAsync<List<ImagemGaleriaResponse>>(http, $"/api/galeria/{ensaioId}"))
                .FirstOrDefault(i => !antes.Contains(i.Id));
            if (nova is not null) return nova;
            await Task.Delay(50);
        }

        throw new TimeoutException("A imagem não foi processada a tempo.");
    }

    protected static async Task ExigirAsync(HttpStatusCode esperado, Task<HttpResponseMessage> chamada)
    {
        ArgumentNullException.ThrowIfNull(chamada);
        var resposta = await chamada;
        Assert.True(esperado == resposta.StatusCode,
            $"{resposta.RequestMessage?.Method} {resposta.RequestMessage?.RequestUri}: esperado {esperado}, veio {resposta.StatusCode}");
    }
}
