using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Xunit;

namespace ClickManager.Tests.Integration;

/// <summary>
/// Nenhuma conta alcança dados de outra, e nenhuma rota protegida responde sem
/// credencial válida. Recurso alheio responde 404, sem revelar que existe.
/// </summary>
public sealed class IsolamentoTests(FabricaDeTestes fabrica) : TestesDeApi(fabrica)
{
    [Theory]
    [InlineData("GET", "/api/auth/me")]
    [InlineData("PUT", "/api/auth/profile")]
    [InlineData("PUT", "/api/auth/senha")]
    [InlineData("DELETE", "/api/auth/me")]
    [InlineData("POST", "/api/auth/foto")]
    [InlineData("DELETE", "/api/auth/foto")]
    [InlineData("PUT", "/api/auth/banner")]
    [InlineData("POST", "/api/auth/banner-imagem")]
    [InlineData("GET", "/api/clientes")]
    [InlineData("POST", "/api/clientes")]
    [InlineData("PUT", "/api/clientes/1")]
    [InlineData("DELETE", "/api/clientes/1")]
    [InlineData("GET", "/api/v1/ensaios/agenda")]
    [InlineData("GET", "/api/v2/ensaios/agenda")]
    [InlineData("GET", "/api/v2/ensaios/1")]
    [InlineData("POST", "/api/ensaios")]
    [InlineData("PUT", "/api/ensaios/1")]
    [InlineData("DELETE", "/api/ensaios/1")]
    [InlineData("POST", "/api/ensaios/1/status")]
    [InlineData("POST", "/api/ensaios/cancelar")]
    [InlineData("GET", "/api/ensaios/indicadores")]
    [InlineData("GET", "/api/contratos")]
    [InlineData("POST", "/api/contratos")]
    [InlineData("PATCH", "/api/contratos/1/assinar")]
    [InlineData("GET", "/api/pagamentos")]
    [InlineData("POST", "/api/pagamentos")]
    [InlineData("PATCH", "/api/pagamentos/1/confirmar")]
    [InlineData("GET", "/api/disponibilidade")]
    [InlineData("PUT", "/api/disponibilidade")]
    [InlineData("GET", "/api/portfolio")]
    [InlineData("POST", "/api/portfolio/upload")]
    [InlineData("PUT", "/api/portfolio/ordem")]
    [InlineData("DELETE", "/api/portfolio/1")]
    [InlineData("GET", "/api/galeria/1")]
    [InlineData("DELETE", "/api/galeria/imagens/1")]
    [InlineData("GET", "/api/galeria/1/link")]
    [InlineData("POST", "/api/galeria/1/link")]
    [InlineData("DELETE", "/api/galeria/1/link")]
    [InlineData("POST", "/api/v2/ensaios/1/imagens")]
    public async Task Rota_protegida_recusa_chamada_sem_token(string metodo, string rota)
    {
        using var pedido = new HttpRequestMessage(new HttpMethod(metodo), rota);
        await ExigirAsync(HttpStatusCode.Unauthorized, Anonimo().SendAsync(pedido));
    }

    [Theory]
    [InlineData("nao-e-um-jwt")]
    [InlineData("YWJjZGVmZ2hpamtsbW5vcA==")]
    [InlineData("eyJhbGciOiJub25lIn0.eyJzdWIiOiIxIn0.")]
    public async Task Token_invalido_e_recusado(string token)
    {
        var http = Anonimo();
        http.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"Bearer {token}");
        await ExigirAsync(HttpStatusCode.Unauthorized, http.GetAsync("/api/clientes"));
    }

    [Fact]
    public async Task Clientes_de_outra_conta_nao_sao_lidos_alterados_nem_excluidos()
    {
        var (dono, intruso) = (await NovaContaAsync(), await NovaContaAsync());
        var cliente = await CriarClienteAsync(dono.Http, "Cliente Privado");

        Assert.Empty(await ObterAsync<List<ClienteResponse>>(intruso.Http, "/api/clientes"));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.PutAsJsonAsync(
            $"/api/clientes/{cliente.Id}", new AtualizarClienteRequest { Nome = "Invadido" }));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.DeleteAsync($"/api/clientes/{cliente.Id}"));
        await ExigirAsync(HttpStatusCode.NotFound,
            intruso.Http.PostAsJsonAsync("/api/ensaios", NovoEnsaio(cliente.Id)));

        var intacto = Assert.Single(await ObterAsync<List<ClienteResponse>>(dono.Http, "/api/clientes"));
        Assert.Equal("Cliente Privado", intacto.Nome);
    }

    [Fact]
    public async Task Ensaio_de_outra_conta_nao_e_lido_alterado_nem_excluido()
    {
        var (dono, intruso) = (await NovaContaAsync(), await NovaContaAsync());
        var ensaio = await NovoEnsaioCompletoAsync(dono.Http);
        var clienteDoIntruso = await CriarClienteAsync(intruso.Http);
        var rota = $"/api/ensaios/{ensaio.Id}";

        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.GetAsync($"/api/v1/ensaios/{ensaio.Id}"));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.GetAsync($"/api/v2/ensaios/{ensaio.Id}"));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.PutAsJsonAsync(rota, NovoEnsaio(clienteDoIntruso.Id)));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.PostAsJsonAsync($"{rota}/status",
            new AlterarStatusEnsaioRequest { Status = StatusEnsaio.Confirmado }, Json.Opcoes));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.PostAsJsonAsync("/api/ensaios/cancelar",
            new CancelarEnsaioRequest { EnsaioId = ensaio.Id, Motivo = "tentativa de invasão" }));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.DeleteAsync(rota));

        var intacto = await ObterAsync<EnsaioResponse>(dono.Http, $"/api/v2/ensaios/{ensaio.Id}");
        Assert.Equal(StatusEnsaio.Agendado, intacto.Status);
    }

    [Fact]
    public async Task Ensaio_proprio_nao_pode_passar_para_cliente_de_outra_conta()
    {
        var (dono, outro) = (await NovaContaAsync(), await NovaContaAsync());
        var ensaio = await NovoEnsaioCompletoAsync(dono.Http);
        var alheio = await CriarClienteAsync(outro.Http);

        await ExigirAsync(HttpStatusCode.NotFound,
            dono.Http.PutAsJsonAsync($"/api/ensaios/{ensaio.Id}", NovoEnsaio(alheio.Id)));
    }

    [Fact]
    public async Task Contrato_e_pagamento_de_outra_conta_sao_inalcancaveis()
    {
        var (dono, intruso) = (await NovaContaAsync(), await NovaContaAsync());
        var ensaio = await NovoEnsaioCompletoAsync(dono.Http);
        var contrato = await ContratoDoEnsaioAsync(dono.Http, ensaio.Id);
        var pagamento = await PagarAsync(dono.Http, ensaio.Id, StatusPagamento.Pendente);

        Assert.Empty(await ObterAsync<List<ContratoResponse>>(intruso.Http, "/api/contratos"));
        Assert.Empty(await ObterAsync<List<PagamentoResponse>>(intruso.Http, "/api/pagamentos"));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.PatchAsync($"/api/contratos/{contrato.Id}/assinar", null));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.PostAsJsonAsync("/api/contratos",
            new GerarContratoRequest { EnsaioId = ensaio.Id, Conteudo = "adulterado" }));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.PatchAsync($"/api/pagamentos/{pagamento.Id}/confirmar", null));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.PostAsJsonAsync("/api/pagamentos", NovoPagamento(ensaio.Id), Json.Opcoes));

        Assert.Equal(StatusContrato.Pendente, (await ContratoDoEnsaioAsync(dono.Http, ensaio.Id)).Status);
        Assert.Equal(StatusPagamento.Pendente, Assert.Single(await ObterAsync<List<PagamentoResponse>>(dono.Http, "/api/pagamentos")).Status);
    }

    [Fact]
    public async Task Galeria_de_outra_conta_e_inalcancavel()
    {
        var (dono, intruso) = (await NovaContaAsync(), await NovaContaAsync());
        var ensaio = await NovoEnsaioCompletoAsync(dono.Http);
        var imagem = await ImagemNaGaleriaAsync(dono.Http, ensaio.Id);

        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.GetAsync($"/api/galeria/{ensaio.Id}"));
        await ExigirAsync(HttpStatusCode.NotFound, EnviarAsync(intruso.Http, $"/api/v2/ensaios/{ensaio.Id}/imagens"));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.DeleteAsync($"/api/galeria/imagens/{imagem.Id}"));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.GetAsync($"/api/galeria/{ensaio.Id}/link"));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.PostAsync($"/api/galeria/{ensaio.Id}/link", null));
        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.DeleteAsync($"/api/galeria/{ensaio.Id}/link"));

        Assert.Single(await ObterAsync<List<ImagemGaleriaResponse>>(dono.Http, $"/api/galeria/{ensaio.Id}"));
    }

    [Fact]
    public async Task Portfolio_de_outra_conta_nao_e_removido_nem_reordenado()
    {
        var (dono, intruso) = (await NovaContaAsync(), await NovaContaAsync());
        var imagem = await LerAsync<PortfolioImagemResponse>(
            await EnviarAsync(dono.Http, "/api/portfolio/upload"), HttpStatusCode.Created);

        await ExigirAsync(HttpStatusCode.NotFound, intruso.Http.DeleteAsync($"/api/portfolio/{imagem.Id}"));
        await ExigirAsync(HttpStatusCode.Conflict, intruso.Http.PutAsJsonAsync("/api/portfolio/ordem",
            new ReordenarPortfolioRequest { Ids = [imagem.Id] }));

        Assert.Single(await ObterAsync<List<PortfolioImagemResponse>>(dono.Http, "/api/portfolio"));
    }

    [Fact]
    public async Task Indicadores_contam_so_a_propria_conta()
    {
        var (dono, outro) = (await NovaContaAsync(), await NovaContaAsync());
        await PagarAsync(dono.Http, (await NovoEnsaioCompletoAsync(dono.Http)).Id);

        var indicadores = await ObterAsync<IndicadoresResponse>(outro.Http, "/api/ensaios/indicadores");
        Assert.Equal(0, indicadores.ClientesAtivos + indicadores.ProximosEnsaios + indicadores.ContratosPendentes);
        Assert.Equal(0m, indicadores.TotalRecebido);
    }
}
