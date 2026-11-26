using System.Collections.ObjectModel;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Responses;
using ClickManager.Mobile.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClickManager.Mobile.ViewModels;

/// <summary>
/// Contratos: contagem de ativos e aguardando assinatura, lista filtrável,
/// geração para um ensaio e registro de assinatura, como no painel web.
/// </summary>
public partial class ContratosViewModel : ViewModelBase
{
    private readonly IContratoService _contratos;
    private readonly IEnsaioService _ensaios;

    private List<ContratoResponse> _todos = new();

    public ObservableCollection<ContratoResponse> Contratos { get; } = new();

    public ObservableCollection<OpcaoFiltro> Filtros { get; } =
    [
        new("todos", "Todos") { Selecionada = true },
        new("pendentes", "Aguardando"),
        new("assinados", "Assinados")
    ];

    [ObservableProperty] private int _ativos;
    [ObservableProperty] private int _aguardando;
    [ObservableProperty] private bool _listaVazia;

    public ContratosViewModel(IContratoService contratos, IEnsaioService ensaios)
    {
        _contratos = contratos;
        _ensaios = ensaios;
        Titulo = "Contratos";
    }

    [RelayCommand]
    private async Task CarregarAsync()
    {
        Carregando = true;
        LimparErro();

        try
        {
            var resultado = await _contratos.ListarAsync();
            ModoOffline = resultado.SemConexao;

            if (resultado is not { Sucesso: true, Dados: not null })
            {
                MensagemErro = resultado.SemConexao
                    ? "Sem conexão. Os contratos são consultados no servidor."
                    : resultado.Erro;
                return;
            }

            _todos = resultado.Dados.OrderByDescending(c => c.CriadoEm).ToList();
            Ativos = _todos.Count(c => c.Status is StatusContrato.Assinado);
            Aguardando = _todos.Count(c => c.Status is StatusContrato.Pendente);
            Filtrar();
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
        var chave = Filtros.First(f => f.Selecionada).Chave;
        var filtrados = chave switch
        {
            "pendentes" => _todos.Where(c => c.Status is StatusContrato.Pendente),
            "assinados" => _todos.Where(c => c.Status is StatusContrato.Assinado),
            _ => _todos
        };

        Contratos.Clear();
        foreach (var c in filtrados)
            Contratos.Add(c);

        ListaVazia = Contratos.Count == 0;
    }

    [RelayCommand]
    private async Task AssinarAsync(ContratoResponse? contrato)
    {
        if (contrato is not { PodeAssinar: true }) return;

        var confirmado = await Shell.Current.DisplayAlertAsync(
            "Registrar assinatura",
            $"Confirmar que o contrato {contrato.Numero} foi assinado por {contrato.ClienteNome}? " +
            "Depois de assinado, o conteúdo não pode mais ser alterado.",
            "Confirmar", "Voltar");

        if (!confirmado) return;

        var resultado = await _contratos.RegistrarAssinaturaAsync(contrato.Id);
        if (resultado.Sucesso)
            await CarregarAsync();
        else
            MensagemErro = resultado.Erro;
    }

    /// <summary>
    /// Novo contrato: o fotógrafo escolhe, entre os ensaios ainda sem contrato,
    /// aquele para o qual o documento será gerado.
    /// </summary>
    [RelayCommand]
    private async Task NovoAsync()
    {
        LimparErro();

        var semContrato = (await _ensaios.ObterAgendaAsync())
            .Where(e => e.ContratoNumero is null && e.Status is not StatusEnsaio.Cancelado)
            .OrderBy(e => e.DataHora)
            .ToList();

        if (semContrato.Count == 0)
        {
            await Shell.Current.DisplayAlertAsync("Novo contrato",
                "Todos os ensaios agendados já possuem contrato.", "Entendi");
            return;
        }

        var rotulos = semContrato.Select(e => $"{e.DataHora:dd/MM} · {e.Titulo} · {e.ClienteNome}")
                                 .ToArray();

        var escolha = await Shell.Current.DisplayActionSheetAsync(
            "Gerar contrato para", "Cancelar", null!, rotulos);

        var indice = Array.IndexOf(rotulos, escolha);
        if (indice < 0) return;

        var resultado = await _contratos.GerarAsync(semContrato[indice].Id);
        if (resultado.Sucesso)
        {
            await _ensaios.ObterAgendaAsync(forcarRede: true);
            await CarregarAsync();
        }
        else
        {
            MensagemErro = resultado.Erro;
        }
    }

    [RelayCommand]
    private Task AbrirEnsaioAsync(ContratoResponse? contrato) =>
        contrato is null
            ? Task.CompletedTask
            : Shell.Current.GoToAsync("ensaio/detalhe",
                new Dictionary<string, object> { ["EnsaioId"] = contrato.EnsaioId });
}
