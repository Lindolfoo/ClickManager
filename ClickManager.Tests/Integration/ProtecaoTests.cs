using System.Net;
using System.Net.Http.Json;
using ClickManager.Contracts.Requests;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace ClickManager.Tests.Integration;

/// <summary>Proteções da borda da API, trazidas da versão original.</summary>
public sealed class ProtecaoTests(FabricaDeTestes fabrica) : IClassFixture<FabricaDeTestes>
{
    [Theory]
    [InlineData("/health", HttpStatusCode.OK)]
    [InlineData("/api/clientes", HttpStatusCode.Unauthorized)]
    public async Task Resposta_traz_cabecalhos_de_seguranca(string rota, HttpStatusCode esperado)
    {
        var resposta = await fabrica.CriarClienteSemRedirecionamento().GetAsync(rota);

        Assert.Equal(esperado, resposta.StatusCode);
        Assert.Equal("nosniff", resposta.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", resposta.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("default-src 'none'", resposta.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Limite_de_tentativas_separa_clientes_atras_do_mesmo_proxy()
    {
        // Fábrica própria: o limite baixo não pode afetar os demais testes.
        await using var propria = new FabricaDeTestes();
        await using var limitada = propria.WithWebHostBuilder(
            b => b.UseSetting("LimiteDeTaxa:TentativasPorMinuto", "1"));
        var http = limitada.CreateClient();

        async Task<HttpStatusCode> TentarAsync(string ip)
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            {
                Content = JsonContent.Create(new LoginRequest { Email = "ninguem@exemplo.local", Senha = "senhaerrada123" }),
            };
            pedido.Headers.Add("X-Forwarded-For", ip);
            return (await http.SendAsync(pedido)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.Unauthorized, await TentarAsync("203.0.113.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await TentarAsync("203.0.113.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await TentarAsync("203.0.113.2"));
    }
}
