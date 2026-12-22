using System.Collections.ObjectModel;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Responses;
using ClickManager.Mobile.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClickManager.Mobile.ViewModels;

/// <summary>
/// Aba financeira: os quatro totais e o histórico da tela de pagamentos do
/// painel web, com o registro de novo pagamento a um toque.
/// </summary>
public partial class FinanceiroViewModel : ViewModelBase
{
    private readonly IPagamentoService _pagamentos;
    private readonly IEnsaioService _ensaios;
    private readonly IFilaSincronizacao _fila;

    public ObservableCollection<PagamentoResponse> Historico { get; } = new();

    [ObservableProperty] private decimal _totalRecebido;
    [ObservableProperty] private decimal _totalPendente;
    [ObservableProperty] private decimal _recebidoNoMes;
    [ObservableProperty] private decimal _mediaMensal;
    [ObservableProperty] private int _pendentesDeEnvio;
    [ObservableProperty] private bool _historicoVazio;

    public FinanceiroViewModel(IPagamentoService pagamentos, IEnsaioService ensaios,
                               IFilaSincronizacao fila)
    {
        _pagamentos = pagamentos;
        _ensaios = ensaios;
        _fila = fila;
        Titulo = "Financeiro";
    }

    [RelayCommand]
    private async Task CarregarAsync()
    {
        Carregando = true;
        LimparErro();

        try
        {
            await _fila.ProcessarPendentesAsync();
            PendentesDeEnvio = await _fila.ContarPendentesAsync();

            var indicadores = await _ensaios.ObterIndicadoresAsync();
            TotalPendente = indicadores.TotalPendente;

            var resultado = await _pagamentos.ListarAsync();
            ModoOffline = resultado.SemConexao;

            if (resultado is not { Sucesso: true, Dados: not null })
            {
                // Sem o histórico, os totais vêm dos indicadores, calculados
                // a partir da agenda guardada no aparelho.
                TotalRecebido = indicadores.TotalRecebido;
                MensagemErro = resultado.SemConexao
                    ? "Sem conexão. O histórico de pagamentos é consultado no servidor."
                    : resultado.Erro;
                HistoricoVazio = Historico.Count == 0;
                return;
            }

            var pagos = resultado.Dados.Where(p => p.Status is StatusPagamento.Pago).ToList();
            var hoje = DateOnly.FromDateTime(DateTime.Today);

            TotalRecebido = pagos.Sum(p => p.Valor);
            RecebidoNoMes = pagos.Where(p => p.DataPagamento is { } d &&
                                             d.Year == hoje.Year && d.Month == hoje.Month)
                                 .Sum(p => p.Valor);

            // Média dos meses com recebimento, como no painel web.
            var meses = pagos.Select(p => p.DataPagamento)
                             .OfType<DateOnly>()
                             .Select(d => (d.Year, d.Month))
                             .Distinct()
                             .Count();
            MediaMensal = meses == 0 ? 0 : TotalRecebido / meses;

            Historico.Clear();
            foreach (var p in resultado.Dados.OrderByDescending(p => p.DataPagamento ?? DateOnly.MaxValue))
                Historico.Add(p);

            HistoricoVazio = Historico.Count == 0;
        }
        finally
        {
            Carregando = false;
        }
    }

    [RelayCommand]
    private Task RegistrarAsync() => Shell.Current.GoToAsync("pagamento/registrar");

    [RelayCommand]
    private Task AbrirEnsaioAsync(PagamentoResponse? pagamento) =>
        pagamento is null
            ? Task.CompletedTask
            : Shell.Current.GoToAsync("ensaio/detalhe",
                new Dictionary<string, object> { ["EnsaioId"] = pagamento.EnsaioId });
}
