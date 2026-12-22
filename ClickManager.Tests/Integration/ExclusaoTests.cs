using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Xunit;

namespace ClickManager.Tests.Integration;

/// <summary>Exclusão de clientes e ensaios: o que tem histórico fica.</summary>
public sealed class ExclusaoTests(FabricaDeTestes fabrica) : TestesDeApi(fabrica)
{
    [Fact]
    public async Task Cliente_sem_ensaios_e_excluido()
    {
        var conta = await NovaContaAsync();
        var cliente = await CriarClienteAsync(conta.Http);

        await ExigirAsync(HttpStatusCode.NoContent, conta.Http.DeleteAsync($"/api/clientes/{cliente.Id}"));
        Assert.Empty(await ObterAsync<List<ClienteResponse>>(conta.Http, "/api/clientes"));
        await ExigirAsync(HttpStatusCode.NotFound, conta.Http.DeleteAsync($"/api/clientes/{cliente.Id}"));
    }

    [Fact]
    public async Task Cliente_com_ensaio_so_sai_depois_do_ensaio()
    {
        var conta = await NovaContaAsync();
        var cliente = await CriarClienteAsync(conta.Http);
        var ensaio = await AgendarAsync(conta.Http, cliente.Id);

        await ExigirAsync(HttpStatusCode.Conflict, conta.Http.DeleteAsync($"/api/clientes/{cliente.Id}"));
        await ExigirAsync(HttpStatusCode.NoContent, conta.Http.DeleteAsync($"/api/ensaios/{ensaio.Id}"));
        await ExigirAsync(HttpStatusCode.NoContent, conta.Http.DeleteAsync($"/api/clientes/{cliente.Id}"));
    }

    [Fact]
    public async Task Ensaio_excluido_leva_contrato_pagamento_pendente_e_arquivos()
    {
        var conta = await NovaContaAsync();
        var ensaio = await NovoEnsaioCompletoAsync(conta.Http);
        await PagarAsync(conta.Http, ensaio.Id, StatusPagamento.Pendente);
        await ImagemNaGaleriaAsync(conta.Http, ensaio.Id);
        var pasta = Path.Combine(Fabrica.PastaArmazenamento, "galerias", $"{ensaio.Id}");
        Assert.True(Directory.Exists(pasta));

        await ExigirAsync(HttpStatusCode.NoContent, conta.Http.DeleteAsync($"/api/ensaios/{ensaio.Id}"));

        await ExigirAsync(HttpStatusCode.NotFound, conta.Http.GetAsync($"/api/v2/ensaios/{ensaio.Id}"));
        Assert.Empty(await ObterAsync<List<ContratoResponse>>(conta.Http, "/api/contratos"));
        Assert.Empty(await ObterAsync<List<PagamentoResponse>>(conta.Http, "/api/pagamentos"));
        Assert.False(Directory.Exists(pasta));
    }

    [Fact]
    public async Task Ensaio_com_contrato_assinado_nao_e_excluido()
    {
        var conta = await NovaContaAsync();
        var ensaio = await NovoEnsaioCompletoAsync(conta.Http);
        var contrato = await ContratoDoEnsaioAsync(conta.Http, ensaio.Id);
        await ExigirAsync(HttpStatusCode.NoContent, conta.Http.PatchAsync($"/api/contratos/{contrato.Id}/assinar", null));

        await ExigirAsync(HttpStatusCode.UnprocessableEntity, conta.Http.DeleteAsync($"/api/ensaios/{ensaio.Id}"));
        Assert.Equal(StatusContrato.Assinado, (await ContratoDoEnsaioAsync(conta.Http, ensaio.Id)).Status);
    }

    [Fact]
    public async Task Ensaio_com_pagamento_recebido_nao_e_excluido()
    {
        var conta = await NovaContaAsync();
        var ensaio = await NovoEnsaioCompletoAsync(conta.Http);
        await PagarAsync(conta.Http, ensaio.Id);

        await ExigirAsync(HttpStatusCode.UnprocessableEntity, conta.Http.DeleteAsync($"/api/ensaios/{ensaio.Id}"));
        Assert.Single(await ObterAsync<List<PagamentoResponse>>(conta.Http, "/api/pagamentos"));
    }

    [Fact]
    public async Task Conta_excluida_leva_ate_contrato_assinado_e_pagamento_recebido()
    {
        // LGPD: a proteção do histórico vale para o ensaio, não para a conta.
        var conta = await NovaContaAsync();
        var ensaio = await NovoEnsaioCompletoAsync(conta.Http);
        await PagarAsync(conta.Http, ensaio.Id);
        await conta.Http.PatchAsync($"/api/contratos/{(await ContratoDoEnsaioAsync(conta.Http, ensaio.Id)).Id}/assinar", null);

        using var pedido = new HttpRequestMessage(HttpMethod.Delete, "/api/auth/me")
        {
            Content = JsonContent.Create(new ExcluirContaRequest { Senha = Senha }),
        };
        await ExigirAsync(HttpStatusCode.NoContent, conta.Http.SendAsync(pedido));
        await ExigirAsync(HttpStatusCode.Unauthorized, Anonimo().PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Email = conta.Email, Senha = Senha }));
        Assert.Empty(await ObterAsync<List<ClienteResponse>>(conta.Http, "/api/clientes"));
    }
}
