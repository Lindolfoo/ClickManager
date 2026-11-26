using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Xunit;

namespace ClickManager.Tests.Integration;

/// <summary>
/// Recursos de gestão consumidos pelo aplicativo. Cada teste cria a própria
/// massa (cliente e ensaio com datas distintas), para não depender da ordem
/// de execução dentro da classe.
/// </summary>
public sealed class GestaoTests(FabricaDeTestes fabrica) : IClassFixture<FabricaDeTestes>
{
    private HttpClient Cliente(long fotografoId = 1)
    {
        var cliente = fabrica.CriarClienteSemRedirecionamento();
        cliente.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", FabricaToken.Emitir(fotografoId));
        return cliente;
    }

    private static async Task<ClienteResponse> CriarClienteAsync(HttpClient http, string nome)
    {
        var resposta = await http.PostAsJsonAsync("/api/clientes", new CriarClienteRequest { Nome = nome });
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<ClienteResponse>())!;
    }

    private static async Task<EnsaioResponse> AgendarAsync(
        HttpClient http, long clienteId, DateTimeOffset quando, decimal valor = 1000m)
    {
        var resposta = await http.PostAsJsonAsync("/api/ensaios", new AgendarEnsaioRequest
        {
            ClienteId = clienteId,
            Titulo = "Ensaio de teste",
            DataHora = quando,
            DuracaoMinutos = 60,
            Valor = valor,
        });
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<EnsaioResponse>())!;
    }

    [Fact]
    public async Task Cliente_e_criado_listado_e_email_repetido_e_recusado()
    {
        var http = Cliente();
        var criado = await http.PostAsJsonAsync("/api/clientes",
            new CriarClienteRequest { Nome = "Ana Souza", Email = "ana.souza@exemplo.local" });
        Assert.Equal(HttpStatusCode.Created, criado.StatusCode);

        var lista = await http.GetFromJsonAsync<List<ClienteResponse>>("/api/clientes");
        Assert.Contains(lista!, c => c.Nome == "Ana Souza");

        var repetido = await http.PostAsJsonAsync("/api/clientes",
            new CriarClienteRequest { Nome = "Outra Ana", Email = "ana.souza@exemplo.local" });
        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
    }

    [Fact]
    public async Task Agendamento_gera_contrato_e_recusa_conflito_de_horario()
    {
        var http = Cliente();
        var cliente = await CriarClienteAsync(http, "Cliente Agenda");
        var quando = new DateTimeOffset(2030, 5, 10, 14, 0, 0, TimeSpan.FromHours(-3));

        var ensaio = await AgendarAsync(http, cliente.Id, quando);
        Assert.StartsWith("CTR", ensaio.ContratoNumero, StringComparison.Ordinal);
        Assert.Equal(StatusContrato.Pendente, ensaio.ContratoStatus);

        // Começa 30 minutos depois, dentro da hora já ocupada.
        var conflito = await http.PostAsJsonAsync("/api/ensaios", new AgendarEnsaioRequest
        {
            ClienteId = cliente.Id, Titulo = "Sobreposto", DataHora = quando.AddMinutes(30),
            DuracaoMinutos = 60, Valor = 100m,
        });
        Assert.Equal(HttpStatusCode.Conflict, conflito.StatusCode);
    }

    [Fact]
    public async Task Pagamento_repetido_com_a_mesma_chave_nao_duplica()
    {
        var http = Cliente();
        var cliente = await CriarClienteAsync(http, "Cliente Pagamento");
        var ensaio = await AgendarAsync(http, cliente.Id,
            new DateTimeOffset(2030, 6, 1, 10, 0, 0, TimeSpan.Zero), valor: 500m);

        var requisicao = new RegistrarPagamentoRequest
        {
            EnsaioId = ensaio.Id, Valor = 500m, Metodo = MetodoPagamento.Pix,
            ChaveIdempotencia = Guid.NewGuid(),
        };

        var primeira = await http.PostAsJsonAsync("/api/pagamentos", requisicao);
        var segunda = await http.PostAsJsonAsync("/api/pagamentos", requisicao);

        Assert.Equal(HttpStatusCode.Created, primeira.StatusCode);
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);

        var id1 = (await primeira.Content.ReadFromJsonAsync<PagamentoResponse>())!.Id;
        var id2 = (await segunda.Content.ReadFromJsonAsync<PagamentoResponse>())!.Id;
        Assert.Equal(id1, id2);

        // Quitado: o ensaio passa a confirmado (RN-01).
        var atualizado = await http.GetFromJsonAsync<EnsaioResponse>($"/api/v2/ensaios/{ensaio.Id}");
        Assert.Equal(StatusEnsaio.Confirmado, atualizado!.Status);
        Assert.Equal(500m, atualizado.TotalPago);

        // Além do saldo devedor (agora zero), é recusado.
        var excedente = await http.PostAsJsonAsync("/api/pagamentos", requisicao with
        {
            Valor = 10m, ChaveIdempotencia = Guid.NewGuid(),
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, excedente.StatusCode);
    }

    [Fact]
    public async Task Cancelamento_proximo_exige_justificativa_e_cancela_o_contrato()
    {
        var http = Cliente();
        var cliente = await CriarClienteAsync(http, "Cliente Cancelamento");

        var amanhaCedo = DateTimeOffset.UtcNow.AddHours(5);
        var proximo = await AgendarAsync(http, cliente.Id, amanhaCedo);

        var semMotivo = await http.PostAsJsonAsync("/api/ensaios/cancelar",
            new CancelarEnsaioRequest { EnsaioId = proximo.Id });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, semMotivo.StatusCode);

        var comMotivo = await http.PostAsJsonAsync("/api/ensaios/cancelar",
            new CancelarEnsaioRequest { EnsaioId = proximo.Id, Motivo = "Cliente adoeceu e remarcará" });
        Assert.Equal(HttpStatusCode.NoContent, comMotivo.StatusCode);

        var cancelado = await http.GetFromJsonAsync<EnsaioResponse>($"/api/v2/ensaios/{proximo.Id}");
        Assert.Equal(StatusEnsaio.Cancelado, cancelado!.Status);
        Assert.Equal(StatusContrato.Cancelado, cancelado.ContratoStatus);
    }

    [Fact]
    public async Task Contrato_e_assinado_uma_unica_vez()
    {
        var http = Cliente();
        var cliente = await CriarClienteAsync(http, "Cliente Contrato");
        var ensaio = await AgendarAsync(http, cliente.Id, new DateTimeOffset(2030, 7, 1, 9, 0, 0, TimeSpan.Zero));

        var contratos = await http.GetFromJsonAsync<List<ContratoResponse>>("/api/contratos");
        var contrato = Assert.Single(contratos!, c => c.EnsaioId == ensaio.Id);

        var assinar = await http.PatchAsync($"/api/contratos/{contrato.Id}/assinar", null);
        Assert.Equal(HttpStatusCode.NoContent, assinar.StatusCode);

        var deNovo = await http.PatchAsync($"/api/contratos/{contrato.Id}/assinar", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, deNovo.StatusCode);

        var duplicado = await http.PostAsJsonAsync("/api/contratos", new GerarContratoRequest { EnsaioId = ensaio.Id });
        Assert.Equal(HttpStatusCode.Conflict, duplicado.StatusCode);
    }

    [Fact]
    public async Task Outro_fotografo_nao_alcanca_dados_alheios()
    {
        var dono = Cliente();
        var cliente = await CriarClienteAsync(dono, "Cliente Privado");

        var intruso = Cliente(fotografoId: 999);
        var lista = await intruso.GetFromJsonAsync<List<ClienteResponse>>("/api/clientes");
        Assert.DoesNotContain(lista!, c => c.Id == cliente.Id);

        var alteracao = await intruso.PutAsJsonAsync($"/api/clientes/{cliente.Id}",
            new AtualizarClienteRequest { Nome = "Invadido" });
        Assert.Equal(HttpStatusCode.NotFound, alteracao.StatusCode);
    }

    [Fact]
    public async Task Disponibilidade_recusa_sobreposicao_e_grava_grade_valida()
    {
        var http = Cliente();

        var sobreposta = await http.PutAsJsonAsync("/api/disponibilidade", new AtualizarDisponibilidadeRequest
        {
            Faixas =
            [
                new() { Dia = DayOfWeek.Monday, Inicio = new(9, 0), Fim = new(12, 0) },
                new() { Dia = DayOfWeek.Monday, Inicio = new(11, 0), Fim = new(14, 0) },
            ],
        });
        Assert.Equal(HttpStatusCode.Conflict, sobreposta.StatusCode);

        var valida = await http.PutAsJsonAsync("/api/disponibilidade", new AtualizarDisponibilidadeRequest
        {
            Faixas =
            [
                new() { Dia = DayOfWeek.Monday, Inicio = new(9, 0), Fim = new(12, 0) },
                new() { Dia = DayOfWeek.Monday, Inicio = new(14, 0), Fim = new(18, 0) },
                new() { Dia = DayOfWeek.Saturday, Inicio = new(8, 0), Fim = new(12, 0), Ativo = false },
            ],
        });
        Assert.Equal(HttpStatusCode.OK, valida.StatusCode);

        var grade = await http.GetFromJsonAsync<DisponibilidadeResponse>("/api/disponibilidade");
        Assert.Equal(3, grade!.Faixas.Count);
    }

    [Fact]
    public async Task Indicadores_respondem_para_o_painel()
    {
        var http = Cliente();
        var indicadores = await http.GetFromJsonAsync<IndicadoresResponse>("/api/ensaios/indicadores");
        Assert.NotNull(indicadores);
        Assert.True(indicadores.ClientesAtivos >= 1);
        Assert.True(indicadores.TotalRecebido >= 1500m);   // 1200 + 300 da massa inicial
    }

    [Fact]
    public async Task Link_da_galeria_abre_e_assinatura_adulterada_e_recusada()
    {
        var http = Cliente();
        var link = await http.GetFromJsonAsync<LinkGaleriaResponse>("/api/galeria/1/link");
        Assert.NotNull(link);
        Assert.True(link.ExpiraEm > DateTimeOffset.UtcNow);

        var anonimo = fabrica.CriarClienteSemRedirecionamento();
        var caminho = new Uri(link.Url).PathAndQuery;

        var pagina = await anonimo.GetAsync(caminho);
        Assert.Equal(HttpStatusCode.OK, pagina.StatusCode);
        Assert.Contains("Ensaio quitado", await pagina.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var adulterada = await anonimo.GetAsync(caminho[..^1] + (caminho[^1] == '0' ? '1' : '0'));
        Assert.Equal(HttpStatusCode.NotFound, adulterada.StatusCode);
    }

    [Fact]
    public async Task Senha_atual_errada_e_recusada()
    {
        var http = Cliente();
        var resposta = await http.PutAsJsonAsync("/api/auth/senha",
            new AlterarSenhaRequest { SenhaAtual = "nao-e-esta", NovaSenha = "novasenha123" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, resposta.StatusCode);
    }
}
