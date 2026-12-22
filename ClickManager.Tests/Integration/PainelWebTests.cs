using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Xunit;

namespace ClickManager.Tests.Integration;

/// <summary>
/// Recursos usados pelo painel web: conta (cadastro, recuperação de senha,
/// exclusão), contato, link revogável da galeria, pagamento pendente e
/// avanço de status. Cada teste cria a própria conta ou massa.
/// </summary>
public sealed partial class PainelWebTests(FabricaDeTestes fabrica) : IClassFixture<FabricaDeTestes>
{
    private HttpClient Anonimo() => fabrica.CriarClienteSemRedirecionamento();

    private HttpClient Autenticado(string token)
    {
        var http = fabrica.CriarClienteSemRedirecionamento();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    private async Task<(HttpClient Http, FotografoResponse Fotografo)> NovaContaAsync(string email, string senha = "senhaforte123")
    {
        var http = Anonimo();
        var cadastro = await http.PostAsJsonAsync("/api/auth/register", new RegistrarFotografoRequest
        {
            Nome = "Fotógrafa Nova", Email = email, Senha = senha, PlanoAtivo = PlanoAssinatura.Profissional,
        }, Json.Opcoes);
        Assert.Equal(HttpStatusCode.Created, cadastro.StatusCode);

        var login = await http.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = email, Senha = senha }, Json.Opcoes);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var dados = (await login.Content.ReadFromJsonAsync<LoginResponse>(Json.Opcoes))!;
        return (Autenticado(dados.Token), dados.Fotografo);
    }

    [Fact]
    public async Task Cadastro_permite_login_e_recusa_email_repetido_com_outra_caixa()
    {
        var (http, fotografo) = await NovaContaAsync("nova.conta@exemplo.local");
        Assert.Equal(PlanoAssinatura.Profissional, fotografo.PlanoAtivo);

        var me = await http.GetFromJsonAsync<FotografoResponse>("/api/auth/me", Json.Opcoes);
        Assert.Equal("nova.conta@exemplo.local", me!.Email);
        Assert.Equal("flores", me.BannerPreset);

        var repetido = await Anonimo().PostAsJsonAsync("/api/auth/register", new RegistrarFotografoRequest
        {
            Nome = "Outra Pessoa", Email = "NOVA.CONTA@exemplo.local", Senha = "outrasenha123",
        }, Json.Opcoes);
        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
    }

    [Fact]
    public async Task Recuperacao_de_senha_troca_a_senha_e_o_link_vale_uma_vez()
    {
        await NovaContaAsync("esqueci@exemplo.local", "senhaantiga123");

        var pedido = await Anonimo().PostAsJsonAsync("/api/auth/forgot-password",
            new EsqueciSenhaRequest { Email = "esqueci@exemplo.local" }, Json.Opcoes);
        Assert.Equal(HttpStatusCode.OK, pedido.StatusCode);

        // E-mail inexistente recebe a mesma resposta e nenhum e-mail sai.
        var antes = fabrica.Emails.Enviados.Count;
        var inexistente = await Anonimo().PostAsJsonAsync("/api/auth/forgot-password",
            new EsqueciSenhaRequest { Email = "ninguem@exemplo.local" }, Json.Opcoes);
        Assert.Equal(HttpStatusCode.OK, inexistente.StatusCode);
        Assert.Equal(antes, fabrica.Emails.Enviados.Count);

        var email = fabrica.Emails.Enviados.Last(e => e.Para == "esqueci@exemplo.local");
        var token = Uri.UnescapeDataString(TokenNoLink().Match(email.Corpo).Groups[1].Value);
        Assert.False(string.IsNullOrEmpty(token));

        var redefinir = new RedefinirSenhaRequest { Token = token, NovaSenha = "senhanova123" };
        Assert.Equal(HttpStatusCode.OK, (await Anonimo().PostAsJsonAsync("/api/auth/reset-password", redefinir, Json.Opcoes)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Anonimo().PostAsJsonAsync("/api/auth/reset-password", redefinir, Json.Opcoes)).StatusCode);

        var login = await Anonimo().PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Email = "esqueci@exemplo.local", Senha = "senhanova123" }, Json.Opcoes);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Exclusao_de_conta_exige_senha_e_apaga_os_dados()
    {
        var (http, _) = await NovaContaAsync("apagar@exemplo.local");
        var cliente = await http.PostAsJsonAsync("/api/clientes", new CriarClienteRequest { Nome = "Cliente da Conta" }, Json.Opcoes);
        var clienteId = (await cliente.Content.ReadFromJsonAsync<ClienteResponse>(Json.Opcoes))!.Id;
        await http.PostAsJsonAsync("/api/ensaios", new AgendarEnsaioRequest
        {
            ClienteId = clienteId, Titulo = "Ensaio da conta", DataHora = new DateTimeOffset(2031, 1, 5, 10, 0, 0, TimeSpan.Zero), Valor = 300m,
        }, Json.Opcoes);

        using var senhaErrada = new HttpRequestMessage(HttpMethod.Delete, "/api/auth/me")
        {
            Content = JsonContent.Create(new ExcluirContaRequest { Senha = "nao-e-esta" }),
        };
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await http.SendAsync(senhaErrada)).StatusCode);

        using var excluir = new HttpRequestMessage(HttpMethod.Delete, "/api/auth/me")
        {
            Content = JsonContent.Create(new ExcluirContaRequest { Senha = "senhaforte123" }),
        };
        Assert.Equal(HttpStatusCode.NoContent, (await http.SendAsync(excluir)).StatusCode);

        var login = await Anonimo().PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Email = "apagar@exemplo.local", Senha = "senhaforte123" }, Json.Opcoes);
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Contato_da_pagina_publica_e_registrado()
    {
        var resposta = await Anonimo().PostAsJsonAsync("/api/contato", new ContatoRequest
        {
            Nome = "Interessado", Email = "lead@exemplo.local", Plano = PlanoAssinatura.Estudio, Mensagem = "Quero conhecer.",
        }, Json.Opcoes);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.True((await resposta.Content.ReadFromJsonAsync<MensagemResponse>(Json.Opcoes))!.Success);
    }

    [Fact]
    public async Task Link_da_galeria_e_gerado_aberto_e_revogado()
    {
        var http = Autenticado(FabricaToken.Emitir(1));

        var semLink = await http.GetFromJsonAsync<LinkGaleriaResponse>("/api/galeria/1/link", Json.Opcoes);
        Assert.False(semLink!.Ativo);

        var gerado = await (await http.PostAsync("/api/galeria/1/link", null)).Content.ReadFromJsonAsync<LinkGaleriaResponse>(Json.Opcoes);
        Assert.True(gerado!.Ativo);
        Assert.StartsWith("http://painel.teste/galeria-publica.html?token=", gerado.Url, StringComparison.Ordinal);

        // Sem regenerar, devolve o mesmo link.
        var mesmo = await (await http.PostAsync("/api/galeria/1/link", null)).Content.ReadFromJsonAsync<LinkGaleriaResponse>(Json.Opcoes);
        Assert.Equal(gerado.Url, mesmo!.Url);

        var token = new Uri(gerado.Url!).Query.Split("token=")[1];
        var publica = await Anonimo().GetFromJsonAsync<GaleriaPublicaResponse>($"/api/galeria-publica/{token}", Json.Opcoes);
        Assert.Equal("Ensaio quitado", publica!.Titulo);
        Assert.Equal("Fotógrafo de Teste", publica.Fotografo.Nome);

        var novo = await (await http.PostAsync("/api/galeria/1/link?regenerar=true", null)).Content.ReadFromJsonAsync<LinkGaleriaResponse>(Json.Opcoes);
        Assert.NotEqual(gerado.Url, novo!.Url);
        Assert.Equal(HttpStatusCode.NotFound, (await Anonimo().GetAsync($"/api/galeria-publica/{token}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync("/api/galeria/1/link")).StatusCode);
        var novoToken = new Uri(novo.Url!).Query.Split("token=")[1];
        Assert.Equal(HttpStatusCode.NotFound, (await Anonimo().GetAsync($"/api/galeria-publica/{novoToken}")).StatusCode);
    }

    [Fact]
    public async Task Pagamento_pendente_so_conta_depois_de_confirmado()
    {
        var http = Autenticado(FabricaToken.Emitir(1));
        var cliente = (await (await http.PostAsJsonAsync("/api/clientes", new CriarClienteRequest { Nome = "Cliente Pendente" }, Json.Opcoes))
            .Content.ReadFromJsonAsync<ClienteResponse>(Json.Opcoes))!;
        var ensaio = (await (await http.PostAsJsonAsync("/api/ensaios", new AgendarEnsaioRequest
        {
            ClienteId = cliente.Id, Titulo = "Ensaio com sinal", DataHora = new DateTimeOffset(2031, 2, 1, 9, 0, 0, TimeSpan.Zero), Valor = 400m,
        }, Json.Opcoes)).Content.ReadFromJsonAsync<EnsaioResponse>(Json.Opcoes))!;

        var registro = await http.PostAsJsonAsync("/api/pagamentos", new RegistrarPagamentoRequest
        {
            EnsaioId = ensaio.Id, Valor = 400m, Metodo = MetodoPagamento.Boleto,
            ChaveIdempotencia = Guid.NewGuid(), Status = StatusPagamento.Pendente,
        }, Json.Opcoes);
        var pendente = (await registro.Content.ReadFromJsonAsync<PagamentoResponse>(Json.Opcoes))!;
        Assert.Equal(StatusPagamento.Pendente, pendente.Status);

        var antes = await http.GetFromJsonAsync<EnsaioResponse>($"/api/v2/ensaios/{ensaio.Id}", Json.Opcoes);
        Assert.Equal(0m, antes!.TotalPago);

        var confirmado = await (await http.PatchAsync($"/api/pagamentos/{pendente.Id}/confirmar", null))
            .Content.ReadFromJsonAsync<PagamentoResponse>(Json.Opcoes);
        Assert.Equal(StatusPagamento.Pago, confirmado!.Status);

        var depois = await http.GetFromJsonAsync<EnsaioResponse>($"/api/v2/ensaios/{ensaio.Id}", Json.Opcoes);
        Assert.Equal(400m, depois!.TotalPago);
        Assert.Equal(StatusEnsaio.Confirmado, depois.Status);

        // Daí em diante: realizado e entregue, sempre pelo grafo de transições.
        var realizado = await http.PostAsJsonAsync($"/api/ensaios/{ensaio.Id}/status",
            new AlterarStatusEnsaioRequest { Status = StatusEnsaio.Realizado }, Json.Opcoes);
        Assert.Equal(HttpStatusCode.OK, realizado.StatusCode);

        var voltar = await http.PostAsJsonAsync($"/api/ensaios/{ensaio.Id}/status",
            new AlterarStatusEnsaioRequest { Status = StatusEnsaio.Confirmado }, Json.Opcoes);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, voltar.StatusCode);
    }

    [Fact]
    public async Task Enumeracoes_saem_como_texto()
    {
        var http = Autenticado(FabricaToken.Emitir(1));
        var json = await http.GetStringAsync("/api/v2/ensaios/1");
        Assert.Contains("\"status\":\"", json, StringComparison.Ordinal);
        Assert.Contains("\"situacaoFinanceira\":\"Pago\"", json, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"token=([A-Za-z0-9_%\-]+)")]
    private static partial Regex TokenNoLink();
}
