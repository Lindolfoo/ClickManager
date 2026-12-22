using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Xunit;

namespace ClickManager.Tests.Integration;

/// <summary>Trocar ou redefinir a senha encerra as sessões abertas em outros aparelhos.</summary>
public sealed class SessaoTests(FabricaDeTestes fabrica) : TestesDeApi(fabrica)
{
    private async Task<HttpClient> EntrarAsync(string email, string senha = Senha)
    {
        var http = Anonimo();
        var sessao = await LerAsync<LoginResponse>(await http.PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Email = email, Senha = senha }));
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessao.Token);
        return http;
    }

    [Fact]
    public async Task Troca_de_senha_mantem_so_o_aparelho_que_trocou()
    {
        var conta = await NovaContaAsync();
        var (este, outro) = (await EntrarAsync(conta.Email), await EntrarAsync(conta.Email));

        var nova = await LerAsync<LoginResponse>(await este.PutAsJsonAsync("/api/auth/senha",
            new AlterarSenhaRequest { SenhaAtual = Senha, NovaSenha = "outrasenha123" }));

        await ExigirAsync(HttpStatusCode.Unauthorized, outro.GetAsync("/api/auth/me"));
        await ExigirAsync(HttpStatusCode.Unauthorized, este.GetAsync("/api/auth/me"));
        este.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", nova.Token);
        await ExigirAsync(HttpStatusCode.OK, este.GetAsync("/api/auth/me"));
    }

    [Fact]
    public async Task Troca_recusada_nao_encerra_nada()
    {
        var conta = await NovaContaAsync();
        var outro = await EntrarAsync(conta.Email);

        await ExigirAsync(HttpStatusCode.UnprocessableEntity, conta.Http.PutAsJsonAsync("/api/auth/senha",
            new AlterarSenhaRequest { SenhaAtual = "senhaerrada123", NovaSenha = "outrasenha123" }));

        await ExigirAsync(HttpStatusCode.OK, conta.Http.GetAsync("/api/auth/me"));
        await ExigirAsync(HttpStatusCode.OK, outro.GetAsync("/api/auth/me"));
    }

    [Fact]
    public async Task Redefinicao_por_email_encerra_todas_as_sessoes_da_conta_e_so_dela()
    {
        var (conta, vizinha) = (await NovaContaAsync(), await NovaContaAsync());
        await ExigirAsync(HttpStatusCode.OK, Anonimo().PostAsJsonAsync("/api/auth/forgot-password",
            new EsqueciSenhaRequest { Email = conta.Email }));
        var corpo = Fabrica.Emails.Enviados.Last(e => e.Para == conta.Email).Corpo;
        var token = Uri.UnescapeDataString(corpo.Split("token=")[1].Split([' ', '\n', '\r'])[0]);

        await ExigirAsync(HttpStatusCode.OK, Anonimo().PostAsJsonAsync("/api/auth/reset-password",
            new RedefinirSenhaRequest { Token = token, NovaSenha = "novasenha123" }));

        await ExigirAsync(HttpStatusCode.Unauthorized, conta.Http.GetAsync("/api/auth/me"));
        await ExigirAsync(HttpStatusCode.OK, vizinha.Http.GetAsync("/api/auth/me"));
        await ExigirAsync(HttpStatusCode.OK, (await EntrarAsync(conta.Email, "novasenha123")).GetAsync("/api/auth/me"));
    }
}
