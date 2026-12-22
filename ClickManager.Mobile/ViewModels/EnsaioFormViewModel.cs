using System.Collections.ObjectModel;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using ClickManager.Mobile.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClickManager.Mobile.ViewModels;

/// <summary>
/// Agendamento e edição de ensaio, com os mesmos campos do formulário do
/// painel. Sem identificador, a tela agenda; com identificador, edita.
/// </summary>
/// <remarks>
/// O agendamento exige conexão: o servidor verifica conflito de horário e gera
/// o identificador do ensaio, e nenhuma das duas coisas pode ser feita no aparelho.
/// </remarks>
[QueryProperty(nameof(EnsaioId), "EnsaioId")]
[QueryProperty(nameof(ClienteIdInicial), "ClienteId")]
public partial class EnsaioFormViewModel : ViewModelBase
{
    private readonly IEnsaioService _ensaios;
    private readonly IClienteService _clientes;

    private List<ClienteResponse> _listaClientes = new();

    public ObservableCollection<string> NomesClientes { get; } = new();

    /// <summary>Durações oferecidas, em minutos, na mesma ordem do seletor.</summary>
    private static readonly int[] Duracoes = [30, 60, 90, 120, 180, 240, 360, 480];
    public IReadOnlyList<string> OpcoesDuracao { get; } =
        ["30 min", "1 h", "1 h 30", "2 h", "3 h", "4 h", "6 h", "8 h"];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Editando))]
    private long _ensaioId;

    [ObservableProperty] private long _clienteIdInicial;
    [ObservableProperty] private int _indiceCliente = -1;
    [ObservableProperty] private string _tituloEnsaio = string.Empty;
    [ObservableProperty] private DateTime _data = DateTime.Today.AddDays(1);
    [ObservableProperty] private TimeSpan _hora = new(10, 0, 0);
    [ObservableProperty] private int _indiceDuracao = 3;
    [ObservableProperty] private string? _local;
    [ObservableProperty] private string? _valorTexto;

    public bool Editando => EnsaioId > 0;
    public DateTime DataMinima => DateTime.Today;

    public EnsaioFormViewModel(IEnsaioService ensaios, IClienteService clientes)
    {
        _ensaios = ensaios;
        _clientes = clientes;
        Titulo = "Agendar ensaio";
    }

    partial void OnEnsaioIdChanged(long value) =>
        Titulo = value > 0 ? "Editar ensaio" : "Agendar ensaio";

    [RelayCommand]
    private async Task CarregarAsync()
    {
        Carregando = true;
        LimparErro();

        try
        {
            _listaClientes = (await _clientes.ListarAsync())
                .OrderBy(c => c.Nome, StringComparer.CurrentCulture).ToList();

            NomesClientes.Clear();
            foreach (var c in _listaClientes)
                NomesClientes.Add(c.Nome);

            if (Editando)
            {
                var resultado = await _ensaios.ObterPorIdAsync(EnsaioId);
                if (resultado is not { Sucesso: true, Dados: not null })
                {
                    MensagemErro = resultado.Erro;
                    return;
                }

                var e = resultado.Dados;
                IndiceCliente = _listaClientes.FindIndex(c => c.Id == e.ClienteId);
                TituloEnsaio = e.Titulo;
                Data = e.DataHora.LocalDateTime.Date;
                Hora = e.DataHora.LocalDateTime.TimeOfDay;
                var duracao = Array.IndexOf(Duracoes, e.DuracaoMinutos);
                IndiceDuracao = duracao >= 0 ? duracao : 3;
                Local = e.Local;
                ValorTexto = Formatos.Valor(e.Valor);
            }
            else if (ClienteIdInicial > 0)
            {
                IndiceCliente = _listaClientes.FindIndex(c => c.Id == ClienteIdInicial);
            }
        }
        finally
        {
            Carregando = false;
        }
    }

    [RelayCommand]
    private async Task SalvarAsync()
    {
        LimparErro();

        if (IndiceCliente < 0 || IndiceCliente >= _listaClientes.Count)
        {
            MensagemErro = "Escolha o cliente do ensaio.";
            return;
        }

        if (string.IsNullOrWhiteSpace(TituloEnsaio))
        {
            MensagemErro = "Informe o título do ensaio.";
            return;
        }

        if (!Formatos.TentarLerValor(ValorTexto, out var valor))
        {
            MensagemErro = "Informe o valor em reais, por exemplo 850,00.";
            return;
        }

        var inicio = new DateTimeOffset(Data.Date + Hora);
        if (!Editando && inicio < DateTimeOffset.Now)
        {
            MensagemErro = "A data e o horário precisam estar no futuro.";
            return;
        }

        var requisicao = new AgendarEnsaioRequest
        {
            ClienteId = _listaClientes[IndiceCliente].Id,
            Titulo = TituloEnsaio.Trim(),
            DataHora = inicio,
            DuracaoMinutos = Duracoes[Math.Clamp(IndiceDuracao, 0, Duracoes.Length - 1)],
            Local = string.IsNullOrWhiteSpace(Local) ? null : Local.Trim(),
            Valor = valor
        };

        Carregando = true;
        try
        {
            var resultado = Editando
                ? await _ensaios.AlterarAsync(EnsaioId, requisicao)
                : await _ensaios.AgendarAsync(requisicao);

            if (resultado is { Sucesso: true, Dados: not null })
            {
                // Atualiza a cópia local para que a agenda já mostre a mudança.
                await _ensaios.ObterAgendaAsync(forcarRede: true);
                await Shell.Current.GoToAsync("..");
                return;
            }

            MensagemErro = resultado.SemConexao
                ? "O agendamento exige conexão com a internet."
                : resultado.Erro;
        }
        finally
        {
            Carregando = false;
        }
    }
}
