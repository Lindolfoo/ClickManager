using System.Globalization;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using ClickManager.Mobile.Storage;

namespace ClickManager.Mobile.Services;

// ─────────────────────────────────────────────────────────────── Ensaios
public interface IEnsaioService
{
    Task<IReadOnlyList<EnsaioResponse>> ObterAgendaAsync(bool forcarRede = false);
    Task<Resultado<EnsaioResponse>> ObterPorIdAsync(long id);
    Task<Resultado<object>> CancelarAsync(long id, string motivo);
    Task<Resultado<EnsaioResponse>> AgendarAsync(AgendarEnsaioRequest requisicao);
    Task<Resultado<EnsaioResponse>> AlterarAsync(long id, AgendarEnsaioRequest requisicao);
    Task<IndicadoresResponse> ObterIndicadoresAsync();
}

public sealed class EnsaioService : IEnsaioService
{
    private readonly IApiClient _api;
    private readonly IBancoLocal _banco;

    public EnsaioService(IApiClient api, IBancoLocal banco)
    {
        _api = api;
        _banco = banco;
    }

    /// <summary>
    /// Devolve primeiro o que está no aparelho e, em seguida, tenta atualizar
    /// pela rede. A tela nunca fica em branco por falta de conexão.
    /// </summary>
    public async Task<IReadOnlyList<EnsaioResponse>> ObterAgendaAsync(bool forcarRede = false)
    {
        // Contrato v2: criado para o aplicativo, com envelope de paginação e
        // carimbo de sincronização (seção 7.8).
        var resultado = await _api.ObterAsync<PaginaResponse<EnsaioResponse>>(
            "api/v2/ensaios/agenda?pagina=1&tamanho=200");

        if (resultado is { Sucesso: true, Dados: not null })
        {
            await _banco.SalvarEnsaiosAsync(resultado.Dados.Itens.Select(Mapear));
            return resultado.Dados.Itens;
        }

        // Sem rede: converte o cache local de volta para o modelo de resposta.
        var locais = await _banco.ObterEnsaiosAsync();
        return locais.Select(MapearDeVolta).ToList();
    }

    public Task<Resultado<EnsaioResponse>> ObterPorIdAsync(long id) =>
        _api.ObterAsync<EnsaioResponse>($"api/v2/ensaios/{id}");

    public Task<Resultado<object>> CancelarAsync(long id, string motivo) =>
        _api.EnviarAsync<CancelarEnsaioRequest, object>(
            "api/ensaios/cancelar",
            new CancelarEnsaioRequest { EnsaioId = id, Motivo = motivo });

    public Task<Resultado<EnsaioResponse>> AgendarAsync(AgendarEnsaioRequest requisicao) =>
        _api.EnviarAsync<AgendarEnsaioRequest, EnsaioResponse>("api/ensaios", requisicao);

    public Task<Resultado<EnsaioResponse>> AlterarAsync(long id, AgendarEnsaioRequest requisicao) =>
        _api.AlterarAsync<AgendarEnsaioRequest, EnsaioResponse>(
            string.Create(CultureInfo.InvariantCulture, $"api/ensaios/{id}"), requisicao);

    /// <summary>
    /// Indicadores da tela inicial. Sem conexão, são recalculados a partir da
    /// agenda mantida no aparelho, para que a primeira tela nunca abra vazia;
    /// nesse caso a contagem de contratos pendentes não é conhecida e fica zerada.
    /// </summary>
    public async Task<IndicadoresResponse> ObterIndicadoresAsync()
    {
        var resultado = await _api.ObterAsync<IndicadoresResponse>("api/ensaios/indicadores");
        if (resultado is { Sucesso: true, Dados: not null })
            return resultado.Dados;

        var agenda = (await _banco.ObterEnsaiosAsync()).Select(MapearDeVolta).ToList();
        var agora = DateTimeOffset.Now;
        var validos = agenda.Where(e => e.Status is not StatusEnsaio.Cancelado).ToList();

        return new IndicadoresResponse
        {
            ProximosEnsaios = validos.Count(e => e.DataHora >= agora),
            ClientesAtivos = validos.Where(e => e.DataHora >= agora)
                                    .Select(e => e.ClienteId).Distinct().Count(),
            TotalRecebido = validos.Sum(e => e.TotalPago),
            TotalPendente = validos.Sum(e => Math.Max(e.SaldoDevedor, 0m)),
            ContratosPendentes = 0
        };
    }

    private static EnsaioLocal Mapear(EnsaioResponse e) => new()
    {
        Id = e.Id,
        Titulo = e.Titulo,
        DataHora = e.DataHora.LocalDateTime,
        Local = e.Local,
        Valor = e.Valor,
        TotalPago = e.TotalPago,
        Status = e.Status.ToString(),
        ClienteId = e.ClienteId,
        ClienteNome = e.ClienteNome,
        ContratoNumero = e.ContratoNumero,
        AtualizadoEm = e.AtualizadoEm.UtcDateTime
    };

    private static EnsaioResponse MapearDeVolta(EnsaioLocal e) => new()
    {
        Id = e.Id,
        Titulo = e.Titulo,
        DataHora = new DateTimeOffset(e.DataHora),
        Local = e.Local,
        Valor = e.Valor,
        TotalPago = e.TotalPago,
        Status = Enum.TryParse<StatusEnsaio>(e.Status, out var s) ? s : StatusEnsaio.Agendado,
        ClienteId = e.ClienteId,
        ClienteNome = e.ClienteNome,
        ContratoNumero = e.ContratoNumero,
        // A situação financeira é derivada no próprio contrato a partir do
        // valor e do total pago; não há o que atribuir.
        AtualizadoEm = new DateTimeOffset(e.AtualizadoEm, TimeSpan.Zero)
    };
}

// ────────────────────────────────────────────────────────────── Clientes
public interface IClienteService
{
    Task<IReadOnlyList<ClienteResponse>> ListarAsync();
    Task<Resultado<ClienteResponse>> CriarAsync(CriarClienteRequest requisicao);
    Task<Resultado<ClienteResponse>> AlterarAsync(long id, AtualizarClienteRequest requisicao);
}

public sealed class ClienteService : IClienteService
{
    private readonly IApiClient _api;
    private readonly IBancoLocal _banco;

    public ClienteService(IApiClient api, IBancoLocal banco)
    {
        _api = api;
        _banco = banco;
    }

    public async Task<IReadOnlyList<ClienteResponse>> ListarAsync()
    {
        var resultado = await _api.ObterAsync<List<ClienteResponse>>("api/clientes");

        if (resultado is { Sucesso: true, Dados: not null })
        {
            await _banco.SalvarClientesAsync(resultado.Dados.Select(c => new ClienteLocal
            {
                Id = c.Id, Nome = c.Nome, Email = c.Email, Telefone = c.Telefone,
                TipoEnsaio = c.TipoEnsaio, Status = c.Status.ToString(),
                AtualizadoEm = c.AtualizadoEm.UtcDateTime
            }));
            return resultado.Dados;
        }

        var locais = await _banco.ObterClientesAsync();
        return locais.Select(c => new ClienteResponse
        {
            Id = c.Id, Nome = c.Nome, Email = c.Email, Telefone = c.Telefone,
            TipoEnsaio = c.TipoEnsaio,
            Status = Enum.TryParse<StatusCliente>(c.Status, out var s) ? s : StatusCliente.Ativo,
            AtualizadoEm = new DateTimeOffset(c.AtualizadoEm, TimeSpan.Zero)
        }).ToList();
    }

    public Task<Resultado<ClienteResponse>> CriarAsync(CriarClienteRequest requisicao) =>
        _api.EnviarAsync<CriarClienteRequest, ClienteResponse>("api/clientes", requisicao);

    public Task<Resultado<ClienteResponse>> AlterarAsync(long id, AtualizarClienteRequest requisicao) =>
        _api.AlterarAsync<AtualizarClienteRequest, ClienteResponse>(
            string.Create(CultureInfo.InvariantCulture, $"api/clientes/{id}"), requisicao);
}

// ──────────────────────────────────────────────────────────── Pagamentos
public interface IPagamentoService
{
    Task<(bool Enviado, string Mensagem)> RegistrarAsync(
        long ensaioId, decimal valor, MetodoPagamento metodo);
    Task<Resultado<List<PagamentoResponse>>> ListarAsync();
}

public sealed class PagamentoService : IPagamentoService
{
    private readonly IApiClient _api;
    private readonly IFilaSincronizacao _fila;
    private readonly IConectividade _conectividade;

    public PagamentoService(IApiClient api, IFilaSincronizacao fila,
                            IConectividade conectividade)
    {
        _api = api;
        _fila = fila;
        _conectividade = conectividade;
    }

    /// <summary>
    /// A chave de idempotência nasce aqui, no instante da ação do fotógrafo.
    /// Se a operação for para a fila e reenviada depois, o servidor reconhece
    /// a repetição e devolve o lançamento já existente, sem duplicar o valor.
    /// </summary>
    public async Task<(bool Enviado, string Mensagem)> RegistrarAsync(
        long ensaioId, decimal valor, MetodoPagamento metodo)
    {
        var requisicao = new RegistrarPagamentoRequest
        {
            EnsaioId = ensaioId,
            Valor = valor,
            Metodo = metodo,
            ChaveIdempotencia = Guid.NewGuid()
        };

        if (!_conectividade.TemConexao)
        {
            await _fila.EnfileirarAsync("api/pagamentos", requisicao,
                                        requisicao.ChaveIdempotencia);
            return (false, "Pagamento salvo no aparelho. Será enviado quando houver conexão.");
        }

        var resultado = await _api.EnviarAsync<RegistrarPagamentoRequest, object>(
            "api/pagamentos", requisicao);

        if (resultado.Sucesso)
            return (true, "Pagamento registrado.");

        if (resultado.SemConexao)
        {
            await _fila.EnfileirarAsync("api/pagamentos", requisicao,
                                        requisicao.ChaveIdempotencia);
            return (false, "Sem conexão. O lançamento ficou na fila de envio.");
        }

        return (false, resultado.Erro ?? "Não foi possível registrar o pagamento.");
    }

    /// <summary>
    /// Histórico de lançamentos. Não há cópia local: o servidor é a fonte de
    /// verdade do dado financeiro (seção 6.5.3), e a tela informa quando está
    /// sem conexão em vez de exibir um histórico possivelmente incompleto.
    /// </summary>
    public Task<Resultado<List<PagamentoResponse>>> ListarAsync() =>
        _api.ObterAsync<List<PagamentoResponse>>("api/pagamentos");
}
