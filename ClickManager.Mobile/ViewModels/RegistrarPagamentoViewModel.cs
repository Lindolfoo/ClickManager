using System.Collections.ObjectModel;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Responses;
using ClickManager.Mobile.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClickManager.Mobile.ViewModels;

/// <summary>
/// Registro de pagamento. Aberta a partir de um ensaio, já sabe a qual sessão o
/// valor se refere; aberta pelo financeiro ou pela tela inicial, oferece a lista
/// de ensaios com saldo em aberto, lida da agenda mantida no aparelho.
/// </summary>
[QueryProperty(nameof(EnsaioId), "EnsaioId")]
public partial class RegistrarPagamentoViewModel : ViewModelBase
{
    private readonly IPagamentoService _pagamentos;
    private readonly IEnsaioService _ensaios;
    private readonly IFilaSincronizacao _fila;

    private List<EnsaioResponse> _emAberto = new();

    public ObservableCollection<string> EnsaiosEmAberto { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SemEnsaio))]
    [NotifyPropertyChangedFor(nameof(ComEnsaio))]
    private long _ensaioId;

    [ObservableProperty] private int _indiceEnsaio = -1;
    [ObservableProperty] private string? _valorTexto;
    [ObservableProperty] private int _indiceMetodo;
    [ObservableProperty] private string? _mensagemSucesso;
    [ObservableProperty] private string? _resumoEnsaio;

    /// <summary>Rótulos das formas de pagamento, na ordem da enumeração.</summary>
    public IReadOnlyList<string> Metodos { get; } =
        ["Pix", "Cartão de crédito", "Cartão de débito", "Dinheiro", "Transferência", "Boleto"];

    public bool SemEnsaio => EnsaioId <= 0;
    public bool ComEnsaio => !SemEnsaio;

    public RegistrarPagamentoViewModel(IPagamentoService pagamentos, IEnsaioService ensaios,
                                       IFilaSincronizacao fila)
    {
        _pagamentos = pagamentos;
        _ensaios = ensaios;
        _fila = fila;
        Titulo = "Registrar pagamento";
    }

    [RelayCommand]
    private async Task CarregarAsync()
    {
        var agenda = await _ensaios.ObterAgendaAsync();

        _emAberto = agenda.Where(e => e.SaldoDevedor > 0 && e.Status is not StatusEnsaio.Cancelado)
                          .OrderBy(e => e.DataHora)
                          .ToList();

        EnsaiosEmAberto.Clear();
        foreach (var e in _emAberto)
            EnsaiosEmAberto.Add($"{e.DataHora:dd/MM} · {e.Titulo} · {e.ClienteNome}");

        AtualizarResumo();
    }

    partial void OnIndiceEnsaioChanged(int value)
    {
        if (value >= 0 && value < _emAberto.Count)
        {
            EnsaioId = _emAberto[value].Id;
            AtualizarResumo();
        }
    }

    private void AtualizarResumo()
    {
        var ensaio = _emAberto.FirstOrDefault(e => e.Id == EnsaioId);
        ResumoEnsaio = ensaio is null
            ? null
            : $"{ensaio.Titulo} · saldo de R$ {Formatos.Valor(ensaio.SaldoDevedor)}";

        // Sugere o saldo devedor, que é o caso mais comum no fim do ensaio.
        if (ensaio is not null && string.IsNullOrWhiteSpace(ValorTexto))
            ValorTexto = Formatos.Valor(ensaio.SaldoDevedor);
    }

    [RelayCommand]
    private async Task RegistrarAsync()
    {
        LimparErro();
        MensagemSucesso = null;

        if (EnsaioId <= 0)
        {
            MensagemErro = "Escolha o ensaio ao qual o pagamento se refere.";
            return;
        }

        if (!Formatos.TentarLerValor(ValorTexto, out var valor) || valor <= 0)
        {
            MensagemErro = "Informe o valor recebido, por exemplo 450,00.";
            return;
        }

        Carregando = true;
        try
        {
            var metodo = (MetodoPagamento)Math.Clamp(IndiceMetodo, 0, Metodos.Count - 1);
            var naFilaAntes = await _fila.ContarPendentesAsync();
            var (enviado, mensagem) = await _pagamentos.RegistrarAsync(EnsaioId, valor, metodo);

            if (enviado)
            {
                await Shell.Current.GoToAsync("..");
                return;
            }

            // O enfileiramento também é sucesso do ponto de vista do fotógrafo:
            // o dado não se perde. Já a recusa por regra de negócio é erro.
            if (await _fila.ContarPendentesAsync() > naFilaAntes)
                MensagemSucesso = mensagem;
            else
                MensagemErro = mensagem;
        }
        finally
        {
            Carregando = false;
        }
    }
}
