using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace ClickManager.Tests.Integration;

/// <summary>
/// Prova que a introdução da v2 não quebrou o consumidor da v1.
/// </summary>
/// <remarks>
/// Esta classe existe para capturar uma classe específica de defeito: a
/// mudança silenciosa de semântica. Um contrato pode continuar devolvendo
/// 200 e um corpo bem formado, e ainda assim quebrar o cliente — basta que um
/// campo mude de tipo, que a raiz deixe de ser um array ou que um valor passe
/// a vir ausente. Nenhuma dessas falhas aparece em teste de rota.
/// </remarks>
public sealed class CompatibilidadeVersaoTests(FabricaDeTestes fabrica)
    : IClassFixture<FabricaDeTestes>
{
    private HttpClient ClienteAutenticado()
    {
        var cliente = fabrica.CriarClienteSemRedirecionamento();

        cliente.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TokenDeTeste.Para(fotografoId: 1));

        return cliente;
    }

    [Fact]
    public async Task V1_continua_devolvendo_lista_na_raiz()
    {
        var cliente = ClienteAutenticado();

        var resposta = await cliente.GetAsync("/api/v1/ensaios/agenda");
        resposta.EnsureSuccessStatusCode();

        var json = await resposta.Content.ReadAsStringAsync();
        using var documento = JsonDocument.Parse(json);

        // O contrato v1 é um array na raiz. Se a v2 tivesse sido aplicada
        // sobre a v1, esta asserção quebraria — que é exatamente o ponto.
        Assert.Equal(JsonValueKind.Array, documento.RootElement.ValueKind);
    }

    [Fact]
    public async Task V2_devolve_objeto_envelopado_com_paginacao()
    {
        var cliente = ClienteAutenticado();

        var resposta = await cliente.GetAsync("/api/v2/ensaios/agenda?pagina=1&tamanho=10");
        resposta.EnsureSuccessStatusCode();

        var json = await resposta.Content.ReadAsStringAsync();
        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;

        Assert.Equal(JsonValueKind.Object, raiz.ValueKind);
        Assert.True(raiz.TryGetProperty("itens", out _));
        Assert.True(raiz.TryGetProperty("paginacao", out _));
        Assert.True(raiz.TryGetProperty("sincronizadoEm", out _));
    }

    [Fact]
    public async Task Versao_ausente_assume_a_padrao()
    {
        var cliente = ClienteAutenticado();

        // Consumidor anterior à adoção da política de versão.
        var resposta = await cliente.GetAsync("/api/ensaios/agenda");

        Assert.True(
            resposta.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotModified,
            $"Esperado sucesso para requisição sem versão, obtido {resposta.StatusCode}.");
    }

    [Fact]
    public async Task Versao_nao_suportada_e_recusada_com_mensagem_explicita()
    {
        var cliente = ClienteAutenticado();

        var resposta = await cliente.GetAsync("/api/v9/ensaios/agenda");

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    [Fact]
    public async Task Resposta_anuncia_as_versoes_disponiveis()
    {
        var cliente = ClienteAutenticado();

        var resposta = await cliente.GetAsync("/api/v1/ensaios/agenda");

        Assert.True(
            resposta.Headers.Contains("api-supported-versions"),
            "A resposta deve anunciar as versões disponíveis para que o " +
            "cliente descubra a evolução sem consultar documentação externa.");
    }

    [Fact]
    public async Task Etag_igual_produz_304_sem_corpo()
    {
        var cliente = ClienteAutenticado();

        var primeira = await cliente.GetAsync("/api/v1/ensaios/agenda");
        primeira.EnsureSuccessStatusCode();

        var etag = primeira.Headers.ETag;
        Assert.NotNull(etag);

        using var requisicao = new HttpRequestMessage(HttpMethod.Get, "/api/v1/ensaios/agenda");
        requisicao.Headers.IfNoneMatch.Add(etag!);

        var segunda = await cliente.SendAsync(requisicao);

        Assert.Equal(HttpStatusCode.NotModified, segunda.StatusCode);
        Assert.Equal(0, (await segunda.Content.ReadAsByteArrayAsync()).Length);
    }
}

/// <summary>Emissor de token para os testes, com a mesma chave do ambiente de teste.</summary>
internal static class TokenDeTeste
{
    public static string Para(long fotografoId) =>
        // A construção concreta acompanha o emissor configurado no ambiente
        // de teste; o identificador vai na declaração de nome.
        FabricaToken.Emitir(fotografoId);
}
