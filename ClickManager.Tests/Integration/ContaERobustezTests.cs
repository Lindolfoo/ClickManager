using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Xunit;

namespace ClickManager.Tests.Integration;

/// <summary>Conta, validação de entrada e comportamento diante de pedidos malformados.</summary>
public sealed class ContaERobustezTests(FabricaDeTestes fabrica) : TestesDeApi(fabrica)
{
    private Task<HttpResponseMessage> EntrarAsync(string email, string senha) =>
        Anonimo().PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = email, Senha = senha });

    [Fact]
    public async Task Login_nao_revela_se_o_email_existe()
    {
        var conta = await NovaContaAsync();
        var errada = await EntrarAsync(conta.Email, "senhaerrada123");
        var inexistente = await EntrarAsync("ninguem@exemplo.local", "senhaerrada123");

        Assert.Equal(HttpStatusCode.Unauthorized, errada.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, inexistente.StatusCode);
        Assert.Equal((await LerAsync<ErroResponse>(errada, HttpStatusCode.Unauthorized)).Detalhe,
                     (await LerAsync<ErroResponse>(inexistente, HttpStatusCode.Unauthorized)).Detalhe);
    }

    [Fact]
    public async Task Troca_de_senha_vale_no_login_seguinte()
    {
        var conta = await NovaContaAsync();
        await ExigirAsync(HttpStatusCode.BadRequest, conta.Http.PutAsJsonAsync("/api/auth/senha",
            new AlterarSenhaRequest { SenhaAtual = Senha, NovaSenha = "curta" }));
        await ExigirAsync(HttpStatusCode.NoContent, conta.Http.PutAsJsonAsync("/api/auth/senha",
            new AlterarSenhaRequest { SenhaAtual = Senha, NovaSenha = "outrasenha123" }));

        await ExigirAsync(HttpStatusCode.Unauthorized, EntrarAsync(conta.Email, Senha));
        await ExigirAsync(HttpStatusCode.OK, EntrarAsync(conta.Email, "outrasenha123"));
    }

    [Fact]
    public async Task Novo_pedido_de_redefinicao_invalida_o_link_anterior()
    {
        var conta = await NovaContaAsync();

        async Task<string> PedirAsync()
        {
            await ExigirAsync(HttpStatusCode.OK, Anonimo().PostAsJsonAsync("/api/auth/forgot-password",
                new EsqueciSenhaRequest { Email = conta.Email }));
            var corpo = Fabrica.Emails.Enviados.Last(e => e.Para == conta.Email).Corpo;
            return Uri.UnescapeDataString(corpo.Split("token=")[1].Split([' ', '\n', '\r'])[0]);
        }

        Task<HttpResponseMessage> RedefinirAsync(string token, string senha) => Anonimo().PostAsJsonAsync(
            "/api/auth/reset-password", new RedefinirSenhaRequest { Token = token, NovaSenha = senha });

        var primeiro = await PedirAsync();
        var segundo = await PedirAsync();

        await ExigirAsync(HttpStatusCode.BadRequest, RedefinirAsync(primeiro, "novasenha123"));
        await ExigirAsync(HttpStatusCode.BadRequest, RedefinirAsync(segundo, "curta"));
        await ExigirAsync(HttpStatusCode.OK, RedefinirAsync(segundo, "novasenha123"));
    }

    [Theory]
    [InlineData("/api/auth/register", """{"nome":"Ana Souza","email":"curta@exemplo.local","senha":"1234567"}""")]
    [InlineData("/api/auth/register", """{"nome":"Ana Souza","email":"sem-arroba","senha":"senhaforte123"}""")]
    [InlineData("/api/contato", """{"nome":"Ana Souza","email":"sem-arroba"}""")]
    [InlineData("/api/contato", """{"nome":"A","email":"ana@exemplo.local"}""")]
    [InlineData("/api/clientes", """{"nome":"A"}""")]
    [InlineData("/api/clientes", """{"nome":"Ana Souza","email":"sem-arroba"}""")]
    [InlineData("/api/clientes", """{"nome": quebrado""")]
    [InlineData("/api/clientes", "")]
    [InlineData("/api/ensaios", """{"clienteId":1,"dataHora":"2030-01-01T10:00:00Z","valor":100}""")]
    [InlineData("/api/ensaios", """{"clienteId":1,"titulo":"Ensaio","dataHora":"2030-01-01T10:00:00Z","valor":-1}""")]
    [InlineData("/api/pagamentos", """{"ensaioId":1,"valor":0,"metodo":"Pix","chaveIdempotencia":"7f1f2f0e-0000-4000-8000-000000000001"}""")]
    public async Task Entrada_invalida_responde_400(string rota, string corpo)
    {
        var conta = await NovaContaAsync();
        using var conteudo = new StringContent(corpo, System.Text.Encoding.UTF8, "application/json");
        await ExigirAsync(HttpStatusCode.BadRequest, conta.Http.PostAsync(rota, conteudo));
    }

    [Fact]
    public async Task Textos_acima_do_limite_respondem_400()
    {
        var conta = await NovaContaAsync();
        var cliente = await CriarClienteAsync(conta.Http);

        await ExigirAsync(HttpStatusCode.BadRequest, conta.Http.PostAsJsonAsync("/api/clientes",
            new CriarClienteRequest { Nome = new string('a', 151) }));
        await ExigirAsync(HttpStatusCode.BadRequest, conta.Http.PostAsJsonAsync("/api/ensaios",
            NovoEnsaio(cliente.Id) with { Titulo = new string('a', 151) }));

        // E-mails acima do tamanho da coluna também são erro de quem chama.
        var longo = new string('a', 300) + "@exemplo.local";
        await ExigirAsync(HttpStatusCode.BadRequest, conta.Http.PostAsJsonAsync("/api/clientes",
            new CriarClienteRequest { Nome = "Ana Souza", Email = longo }));
        await ExigirAsync(HttpStatusCode.BadRequest, Anonimo().PostAsJsonAsync("/api/contato",
            new ContatoRequest { Nome = "Ana Souza", Email = longo }));
        await ExigirAsync(HttpStatusCode.BadRequest, Anonimo().PostAsJsonAsync("/api/auth/register",
            new RegistrarFotografoRequest { Nome = "Ana Souza", Email = longo, Senha = Senha }));
    }

    [Fact]
    public async Task Tipo_de_conteudo_errado_responde_415()
    {
        var conta = await NovaContaAsync();
        using var conteudo = new StringContent("nome=Ana", System.Text.Encoding.UTF8, "text/plain");
        await ExigirAsync(HttpStatusCode.UnsupportedMediaType, conta.Http.PostAsync("/api/clientes", conteudo));
    }

    [Theory]
    [InlineData("GET", "/api/v2/ensaios/999999")]
    [InlineData("DELETE", "/api/ensaios/999999")]
    [InlineData("DELETE", "/api/clientes/999999")]
    [InlineData("DELETE", "/api/portfolio/999999")]
    [InlineData("DELETE", "/api/galeria/imagens/999999")]
    [InlineData("PATCH", "/api/contratos/999999/assinar")]
    [InlineData("PATCH", "/api/pagamentos/999999/confirmar")]
    [InlineData("GET", "/api/galeria-publica/token-inexistente")]
    public async Task Recurso_inexistente_responde_404(string metodo, string rota)
    {
        var conta = await NovaContaAsync();
        using var pedido = new HttpRequestMessage(new HttpMethod(metodo), rota);
        await ExigirAsync(HttpStatusCode.NotFound, conta.Http.SendAsync(pedido));
    }

    [Fact]
    public async Task Texto_hostil_e_guardado_literalmente()
    {
        var conta = await NovaContaAsync();
        const string Hostil = "<script>alert(1)</script>'; DROP TABLE clientes; --";
        await CriarClienteAsync(conta.Http, Hostil);
        Assert.Equal(Hostil, Assert.Single(await ObterAsync<List<ClienteResponse>>(conta.Http, "/api/clientes")).Nome);
    }

    [Fact]
    public async Task Agenda_filtra_por_periodo_e_recusa_data_invalida()
    {
        var conta = await NovaContaAsync();
        var ensaio = await NovoEnsaioCompletoAsync(conta.Http);
        var dia = ensaio.DataHora.UtcDateTime;

        async Task<int> ContarAsync(DateTime de, DateTime ate) => (await ObterAsync<List<EnsaioResponse>>(
            conta.Http, $"/api/v1/ensaios/agenda?de={de:yyyy-MM-dd}&ate={ate:yyyy-MM-dd}")).Count;

        Assert.Equal(1, await ContarAsync(dia.AddDays(-1), dia.AddDays(1)));
        Assert.Equal(0, await ContarAsync(dia.AddDays(5), dia.AddDays(6)));

        // 23h30 em Brasília já é o dia seguinte em UTC, mas pertence ao dia local.
        var cliente = await CriarClienteAsync(conta.Http, "Cliente Noturno");
        await ExigirAsync(HttpStatusCode.Created, conta.Http.PostAsJsonAsync("/api/ensaios",
            NovoEnsaio(cliente.Id) with { DataHora = new DateTimeOffset(2040, 5, 10, 23, 30, 0, TimeSpan.FromHours(-3)) }));
        Assert.Equal(1, await ContarAsync(new DateTime(2040, 5, 10), new DateTime(2040, 5, 10)));
        Assert.Equal(0, await ContarAsync(new DateTime(2040, 5, 11), new DateTime(2040, 5, 11)));
        Assert.Single((await ObterAsync<PaginaResponse<EnsaioResponse>>(
            conta.Http, "/api/v2/ensaios/agenda?de=2040-05-10&ate=2040-05-10")).Itens);
        await ExigirAsync(HttpStatusCode.BadRequest, conta.Http.GetAsync("/api/v1/ensaios/agenda?de=ontem"));
    }

    [Fact]
    public async Task Cadastros_simultaneos_sao_todos_atendidos()
    {
        // O SQLite serializa escritas; a concorrência real é a do PostgreSQL.
        if (!FabricaDeTestes.UsaPostgres) return;

        var contas = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => NovaContaAsync()));
        Assert.Equal(10, contas.Select(c => c.Id).Distinct().Count());
    }
}
