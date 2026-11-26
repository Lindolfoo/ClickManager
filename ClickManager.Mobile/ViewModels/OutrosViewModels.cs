using System.Collections.ObjectModel;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Responses;
using ClickManager.Mobile.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClickManager.Mobile.ViewModels;

public partial class ClientesViewModel : ViewModelBase
{
    private readonly IClienteService _clientes;

    public ObservableCollection<ClienteResponse> Clientes { get; } = new();

    [ObservableProperty] private string _busca = string.Empty;
    [ObservableProperty] private bool _listaVazia;

    private List<ClienteResponse> _todos = new();

    public ClientesViewModel(IClienteService clientes)
    {
        _clientes = clientes;
        Titulo = "Clientes";
    }

    [RelayCommand]
    private async Task CarregarAsync()
    {
        Carregando = true;
        try
        {
            _todos = (await _clientes.ListarAsync()).ToList();
            Filtrar();
        }
        finally { Carregando = false; }
    }

    partial void OnBuscaChanged(string value) => Filtrar();

    [RelayCommand]
    private Task AbrirFichaAsync(ClienteResponse? cliente) =>
        cliente is null
            ? Task.CompletedTask
            : Shell.Current.GoToAsync("cliente/ficha",
                new Dictionary<string, object> { ["Cliente"] = cliente });

    [RelayCommand]
    private Task NovoAsync() => Shell.Current.GoToAsync("cliente/novo");

    private void Filtrar()
    {
        var termo = Busca.Trim();

        var filtrados = string.IsNullOrWhiteSpace(termo)
            ? _todos
            : _todos.Where(c => c.Nome.Contains(termo, StringComparison.OrdinalIgnoreCase))
                    .ToList();

        Clientes.Clear();
        foreach (var c in filtrados) Clientes.Add(c);
        ListaVazia = Clientes.Count == 0;
    }
}

[QueryProperty(nameof(EnsaioId), "EnsaioId")]
public partial class EnsaioDetalheViewModel : ViewModelBase
{
    private readonly IEnsaioService _ensaios;
    private readonly IContratoService _contratos;

    [ObservableProperty] private long _ensaioId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SemContrato))]
    [NotifyPropertyChangedFor(nameof(ContratoPendente))]
    [NotifyPropertyChangedFor(nameof(PodeAlterar))]
    private EnsaioResponse? _ensaio;

    /// <summary>Ensaio ainda sem contrato: a tela oferece a geração.</summary>
    public bool SemContrato => Ensaio is { ContratoNumero: null } &&
                               Ensaio.Status is not StatusEnsaio.Cancelado;

    /// <summary>Contrato gerado e não assinado: a tela oferece o registro de assinatura.</summary>
    public bool ContratoPendente => Ensaio?.ContratoStatus is StatusContrato.Pendente;

    /// <summary>Ensaio encerrado não é editado nem cancelado; apenas consultado.</summary>
    public bool PodeAlterar => Ensaio?.Status is StatusEnsaio.Agendado or StatusEnsaio.Confirmado;

    public EnsaioDetalheViewModel(IEnsaioService ensaios, IContratoService contratos)
    {
        _ensaios = ensaios;
        _contratos = contratos;
        Titulo = "Detalhe do ensaio";
    }

    partial void OnEnsaioIdChanged(long value) => _ = CarregarAsync();

    [RelayCommand]
    private async Task CarregarAsync()
    {
        if (EnsaioId <= 0) return;

        Carregando = true;
        try
        {
            var resultado = await _ensaios.ObterPorIdAsync(EnsaioId);

            if (resultado is { Sucesso: true, Dados: not null })
            {
                Ensaio = resultado.Dados;
                Titulo = Ensaio.Titulo;
            }
            else
            {
                MensagemErro = resultado.Erro;
            }
        }
        finally { Carregando = false; }
    }

    [RelayCommand]
    private async Task RegistrarPagamentoAsync() =>
        await Shell.Current.GoToAsync("pagamento/registrar",
            new Dictionary<string, object> { ["EnsaioId"] = EnsaioId });

    [RelayCommand]
    private async Task AbrirGaleriaAsync() =>
        await Shell.Current.GoToAsync("ensaio/galeria",
            new Dictionary<string, object> { ["EnsaioId"] = EnsaioId });

    [RelayCommand]
    private async Task CancelarAsync()
    {
        // Ação destrutiva: confirmação explícita antes de prosseguir.
        var confirmado = await Shell.Current.DisplayAlertAsync(
            "Cancelar ensaio",
            "Esta ação não pode ser desfeita. Deseja continuar?",
            "Sim, cancelar", "Voltar");

        if (!confirmado) return;

        var motivo = await Shell.Current.DisplayPromptAsync(
            "Motivo do cancelamento",
            "Cancelamentos com menos de 24 horas exigem justificativa.",
            maxLength: 500);

        if (string.IsNullOrWhiteSpace(motivo)) return;

        var resultado = await _ensaios.CancelarAsync(EnsaioId, motivo);

        if (resultado.Sucesso)
        {
            await _ensaios.ObterAgendaAsync(forcarRede: true);
            await Shell.Current.GoToAsync("..");
        }
        else
        {
            MensagemErro = resultado.Erro;
        }
    }

    [RelayCommand]
    private Task EditarAsync() =>
        Shell.Current.GoToAsync("ensaio/novo",
            new Dictionary<string, object> { ["EnsaioId"] = EnsaioId });

    [RelayCommand]
    private async Task GerarContratoAsync()
    {
        LimparErro();
        var resultado = await _contratos.GerarAsync(EnsaioId);

        if (resultado.Sucesso)
            await CarregarAsync();
        else
            MensagemErro = resultado.SemConexao
                ? "A geração do contrato exige conexão com a internet."
                : resultado.Erro;
    }

    [RelayCommand]
    private async Task RegistrarAssinaturaAsync()
    {
        LimparErro();

        var confirmado = await Shell.Current.DisplayAlertAsync(
            "Registrar assinatura",
            "Confirmar que o cliente assinou o contrato? Depois disso o conteúdo não pode mais ser alterado.",
            "Confirmar", "Voltar");

        if (!confirmado) return;

        // A resposta do ensaio traz o número, e não o identificador do contrato;
        // a lista de contratos faz a correspondência pelo ensaio.
        var lista = await _contratos.ListarAsync();
        var contrato = lista.Dados?.FirstOrDefault(c => c.EnsaioId == EnsaioId);

        if (contrato is null)
        {
            MensagemErro = lista.Erro ?? "Contrato não encontrado.";
            return;
        }

        var resultado = await _contratos.RegistrarAssinaturaAsync(contrato.Id);
        if (resultado.Sucesso)
            await CarregarAsync();
        else
            MensagemErro = resultado.Erro;
    }
}
