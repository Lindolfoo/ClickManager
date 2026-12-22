using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Xunit;

namespace ClickManager.Tests.Integration;

/// <summary>Portfólio, galeria, link público e imagens do perfil.</summary>
public sealed class ImagensTests(FabricaDeTestes fabrica) : TestesDeApi(fabrica)
{
    private static async Task<long> NoPortfolioAsync(HttpClient http) =>
        (await LerAsync<PortfolioImagemResponse>(await EnviarAsync(http, "/api/portfolio/upload"), HttpStatusCode.Created)).Id;

    private static async Task<List<long>> OrdemAsync(HttpClient http) =>
        (await ObterAsync<List<PortfolioImagemResponse>>(http, "/api/portfolio")).ConvertAll(i => i.Id);

    [Fact]
    public async Task Portfolio_guarda_a_ordem_escolhida()
    {
        var http = (await NovaContaAsync()).Http;
        var (a, b, c) = (await NoPortfolioAsync(http), await NoPortfolioAsync(http), await NoPortfolioAsync(http));
        Assert.Equal([a, b, c], await OrdemAsync(http));

        await ExigirAsync(HttpStatusCode.NoContent,
            http.PutAsJsonAsync("/api/portfolio/ordem", new ReordenarPortfolioRequest { Ids = [c, a, b] }));
        Assert.Equal([c, a, b], await OrdemAsync(http));

        // Imagem nova entra no fim mesmo depois de uma remoção no meio.
        await ExigirAsync(HttpStatusCode.NoContent, http.DeleteAsync($"/api/portfolio/{a}"));
        var d = await NoPortfolioAsync(http);
        Assert.Equal([c, b, d], await OrdemAsync(http));
    }

    [Fact]
    public async Task Portfolio_recusa_ordem_incompleta_ou_repetida()
    {
        var http = (await NovaContaAsync()).Http;
        var (a, b) = (await NoPortfolioAsync(http), await NoPortfolioAsync(http));

        await ExigirAsync(HttpStatusCode.Conflict, http.PutAsJsonAsync("/api/portfolio/ordem", new ReordenarPortfolioRequest { Ids = [b] }));
        await ExigirAsync(HttpStatusCode.Conflict, http.PutAsJsonAsync("/api/portfolio/ordem", new ReordenarPortfolioRequest { Ids = [b, b] }));
        await ExigirAsync(HttpStatusCode.BadRequest, http.PutAsJsonAsync("/api/portfolio/ordem", new { }));
        Assert.Equal([a, b], await OrdemAsync(http));
    }

    [Theory]
    [InlineData("/api/portfolio/upload")]
    [InlineData("/api/auth/foto")]
    [InlineData("/api/auth/banner-imagem")]
    [InlineData("/api/v2/ensaios/{ensaio}/imagens")]
    public async Task Envio_recusa_formato_nao_aceito_e_arquivo_vazio(string rota)
    {
        ArgumentNullException.ThrowIfNull(rota);
        var http = (await NovaContaAsync()).Http;
        var ensaio = await NovoEnsaioCompletoAsync(http);
        rota = rota.Replace("{ensaio}", $"{ensaio.Id}", StringComparison.Ordinal);

        await ExigirAsync(HttpStatusCode.BadRequest, EnviarAsync(http, rota, "pagina.html"));
        await ExigirAsync(HttpStatusCode.BadRequest, EnviarAsync(http, rota, "vazia.png", []));
    }

    [Fact]
    public async Task Imagem_removida_da_galeria_some_da_lista_e_do_disco()
    {
        var http = (await NovaContaAsync()).Http;
        var ensaio = await NovoEnsaioCompletoAsync(http);
        var imagem = await ImagemNaGaleriaAsync(http, ensaio.Id);
        await ExigirAsync(HttpStatusCode.OK, Anonimo().GetAsync(new Uri(imagem.Url).PathAndQuery));

        await ExigirAsync(HttpStatusCode.NoContent, http.DeleteAsync($"/api/galeria/imagens/{imagem.Id}"));

        Assert.Empty(await ObterAsync<List<ImagemGaleriaResponse>>(http, $"/api/galeria/{ensaio.Id}"));
        await ExigirAsync(HttpStatusCode.NotFound, Anonimo().GetAsync(new Uri(imagem.Url).PathAndQuery));
        await ExigirAsync(HttpStatusCode.NotFound, http.DeleteAsync($"/api/galeria/imagens/{imagem.Id}"));
    }

    [Fact]
    public async Task Link_regenerado_invalida_o_anterior_e_nao_expoe_dados_internos()
    {
        var http = (await NovaContaAsync()).Http;
        var ensaio = await NovoEnsaioCompletoAsync(http);
        await ImagemNaGaleriaAsync(http, ensaio.Id);

        async Task<string> TokenAsync(string consulta) =>
            (await LerAsync<LinkGaleriaResponse>(await http.PostAsync($"/api/galeria/{ensaio.Id}/link{consulta}", null)))
                .Url!.Split("token=")[1];

        var primeiro = await TokenAsync("");
        Assert.Equal(primeiro, await TokenAsync(""));
        var segundo = await TokenAsync("?regenerar=true");

        await ExigirAsync(HttpStatusCode.NotFound, Anonimo().GetAsync($"/api/galeria-publica/{primeiro}"));
        var corpo = await Anonimo().GetStringAsync($"/api/galeria-publica/{segundo}");
        Assert.Contains("imagens", corpo, StringComparison.Ordinal);
        foreach (var campo in new[] { "valor", "clienteId", "clienteNome", "email", "telefone" })
            Assert.DoesNotContain($"\"{campo}\"", corpo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Foto_e_banner_do_perfil_sao_trocados_e_removidos()
    {
        var http = (await NovaContaAsync()).Http;

        Assert.NotNull((await LerAsync<FotografoResponse>(await EnviarAsync(http, "/api/auth/foto"))).FotoUrl);
        Assert.NotNull((await ObterAsync<FotografoResponse>(http, "/api/auth/me")).FotoUrl);
        Assert.Null((await LerAsync<FotografoResponse>(await http.DeleteAsync("/api/auth/foto"))).FotoUrl);

        var proprio = await LerAsync<FotografoResponse>(await EnviarAsync(http, "/api/auth/banner-imagem"));
        Assert.Equal("custom", proprio.BannerPreset);
        Assert.NotNull(proprio.BannerUrl);

        var preset = await LerAsync<FotografoResponse>(
            await http.PutAsJsonAsync("/api/auth/banner", new AlterarBannerRequest { Preset = "ceu" }));
        Assert.Equal("ceu", preset.BannerPreset);
        Assert.Null(preset.BannerUrl);
        await ExigirAsync(HttpStatusCode.BadRequest,
            http.PutAsJsonAsync("/api/auth/banner", new AlterarBannerRequest { Preset = "inexistente" }));
    }
}
