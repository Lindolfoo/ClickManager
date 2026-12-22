using System.Collections.ObjectModel;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Responses;
using ClickManager.Mobile.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClickManager.Mobile.ViewModels;

public partial class AgendaViewModel : ViewModelBase
{
    private readonly IEnsaioService _ensaios;
    private readonly IFilaSincronizacao _fila;
    private readonly IConectividade _conectividade;

    private List<EnsaioResponse> _todos = new();

    public ObservableCollection<EnsaioResponse> Ensaios { get; } = new();

    /// <summary>Mesmos recortes da lista de sessões do painel web.</summary>
    public ObservableCollection<OpcaoFiltro> Filtros { get; } =
    [
        new("proximos", "Próximos") { Selecionada = true },
        new("realizados", "Realizados"),
        new("cancelados", "Cancelados"),
        new("todos", "Todos")
    ];

    [ObservableProperty] private int _pendentesDeEnvio;
    [ObservableProperty] private bool _listaVazia;

    public AgendaViewModel(IEnsaioService ensaios, IFilaSincronizacao fila,
                           IConectividade conectividade)
    {
        _ensaios = ensaios;
        _fila = fila;
        _conectividade = conectividade;
        Titulo = "Minha Agenda";
    }

    [RelayCommand]
    private async Task CarregarAsync()
    {
        Carregando = true;
        LimparErro();

        try
        {
            ModoOffline = !_conectividade.TemConexao;

            // Antes de ler, tenta esvaziar o que foi registrado sem conexão.
            await _fila.ProcessarPendentesAsync();
            PendentesDeEnvio = await _fila.ContarPendentesAsync();

            _todos = (await _ensaios.ObterAgendaAsync()).ToList();
            Filtrar();

            if (ModoOffline && _todos.Count > 0)
                MensagemErro = "Exibindo dados salvos no aparelho.";
        }
        finally
        {
            Carregando = false;
        }
    }

    [RelayCommand]
    private void SelecionarFiltro(OpcaoFiltro? opcao)
    {
        if (opcao is null) return;

        foreach (var f in Filtros)
            f.Selecionada = ReferenceEquals(f, opcao);

        Filtrar();
    }

    private void Filtrar()
    {
        var agora = DateTimeOffset.Now;
        var chave = Filtros.First(f => f.Selecionada).Chave;

        IEnumerable<EnsaioResponse> filtrados = chave switch
        {
            "proximos" => _todos.Where(e => e.DataHora >= agora &&
                                            e.Status is not StatusEnsaio.Cancelado)
                                .OrderBy(e => e.DataHora),
            "realizados" => _todos.Where(e => e.Status is StatusEnsaio.Realizado or StatusEnsaio.Entregue)
                                  .OrderByDescending(e => e.DataHora),
            "cancelados" => _todos.Where(e => e.Status is StatusEnsaio.Cancelado)
                                  .OrderByDescending(e => e.DataHora),
            _ => _todos.OrderBy(e => e.DataHora)
        };

        Ensaios.Clear();
        foreach (var e in filtrados)
            Ensaios.Add(e);

        ListaVazia = Ensaios.Count == 0;
    }

    [RelayCommand]
    private Task AbrirDetalheAsync(EnsaioResponse? ensaio)
    {
        if (ensaio is null) return Task.CompletedTask;

        return Shell.Current.GoToAsync("ensaio/detalhe",
            new Dictionary<string, object> { ["EnsaioId"] = ensaio.Id });
    }

    [RelayCommand]
    private Task AgendarAsync() => Shell.Current.GoToAsync("ensaio/novo");
}
