using System.Collections.ObjectModel;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Responses;
using ClickManager.Mobile.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClickManager.Mobile.ViewModels;

/// <summary>
/// Tela inicial: os mesmos quatro indicadores do dashboard do painel web, a
/// agenda dos próximos sete dias e atalhos para as ações mais frequentes.
/// </summary>
public partial class InicioViewModel : ViewModelBase
{
    private readonly IEnsaioService _ensaios;
    private readonly IAutenticacaoService _autenticacao;
    private readonly IConectividade _conectividade;

    public ObservableCollection<EnsaioResponse> ProximaSemana { get; } = new();

    [ObservableProperty] private int _proximosEnsaios;
    [ObservableProperty] private int _clientesAtivos;
    [ObservableProperty] private decimal _totalRecebido;
    [ObservableProperty] private decimal _totalPendente;
    [ObservableProperty] private int _contratosPendentes;
    [ObservableProperty] private string _saudacao = "Olá";
    [ObservableProperty] private bool _semanaVazia;

    public InicioViewModel(IEnsaioService ensaios, IAutenticacaoService autenticacao,
                           IConectividade conectividade)
    {
        _ensaios = ensaios;
        _autenticacao = autenticacao;
        _conectividade = conectividade;
        Titulo = "Início";
    }

    [RelayCommand]
    private async Task CarregarAsync()
    {
        Carregando = true;
        LimparErro();

        try
        {
            ModoOffline = !_conectividade.TemConexao;

            var nome = (await _autenticacao.ObterFotografoAsync())?.Nome.Split(' ')[0];
            Saudacao = string.IsNullOrWhiteSpace(nome) ? "Olá" : $"Olá, {nome}";

            var indicadores = await _ensaios.ObterIndicadoresAsync();
            ProximosEnsaios = indicadores.ProximosEnsaios;
            ClientesAtivos = indicadores.ClientesAtivos;
            TotalRecebido = indicadores.TotalRecebido;
            TotalPendente = indicadores.TotalPendente;
            ContratosPendentes = indicadores.ContratosPendentes;

            var agora = DateTimeOffset.Now;
            var limite = agora.Date.AddDays(7);
            var agenda = await _ensaios.ObterAgendaAsync();

            ProximaSemana.Clear();
            foreach (var e in agenda.Where(e => e.DataHora >= agora && e.DataHora < limite &&
                                                e.Status is not StatusEnsaio.Cancelado)
                                    .OrderBy(e => e.DataHora))
            {
                ProximaSemana.Add(e);
            }

            SemanaVazia = ProximaSemana.Count == 0;
        }
        finally
        {
            Carregando = false;
        }
    }

    [RelayCommand]
    private Task AbrirDetalheAsync(EnsaioResponse? ensaio) =>
        ensaio is null
            ? Task.CompletedTask
            : Shell.Current.GoToAsync("ensaio/detalhe",
                new Dictionary<string, object> { ["EnsaioId"] = ensaio.Id });

    [RelayCommand]
    private Task AgendarEnsaioAsync() => Shell.Current.GoToAsync("ensaio/novo");

    [RelayCommand]
    private Task NovoClienteAsync() => Shell.Current.GoToAsync("cliente/novo");

    [RelayCommand]
    private Task RegistrarPagamentoAsync() => Shell.Current.GoToAsync("pagamento/registrar");

    [RelayCommand]
    private Task VerAgendaAsync() => Shell.Current.GoToAsync("//agenda");

    [RelayCommand]
    private Task VerContratosAsync() => Shell.Current.GoToAsync("contratos");
}
