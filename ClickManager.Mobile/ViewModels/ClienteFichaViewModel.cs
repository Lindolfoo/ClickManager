using System.Collections.ObjectModel;
using ClickManager.Contracts.Responses;
using ClickManager.Mobile.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClickManager.Mobile.ViewModels;

/// <summary>
/// Ficha do cliente: contato e histórico de ensaios em mãos durante o
/// atendimento (história de usuário 7). O histórico vem da mesma agenda
/// mantida no aparelho, de modo que a ficha também abre sem conexão.
/// </summary>
[QueryProperty(nameof(Cliente), "Cliente")]
public partial class ClienteFichaViewModel : ViewModelBase
{
    private readonly IEnsaioService _ensaios;

    [ObservableProperty] private ClienteResponse? _cliente;
    [ObservableProperty] private bool _semEnsaios;

    public ObservableCollection<EnsaioResponse> Ensaios { get; } = new();

    public ClienteFichaViewModel(IEnsaioService ensaios)
    {
        _ensaios = ensaios;
        Titulo = "Ficha do cliente";
    }

    [ObservableProperty] private string _iniciais = "CM";

    public bool TemTelefone => !string.IsNullOrWhiteSpace(Cliente?.Telefone);
    public bool TemEmail => !string.IsNullOrWhiteSpace(Cliente?.Email);

    partial void OnClienteChanged(ClienteResponse? value)
    {
        Iniciais = Formatos.Iniciais(value?.Nome);
        OnPropertyChanged(nameof(TemTelefone));
        OnPropertyChanged(nameof(TemEmail));
        _ = CarregarAsync();
    }

    [RelayCommand]
    private async Task CarregarAsync()
    {
        if (Cliente is null) return;

        Carregando = true;
        try
        {
            var agenda = await _ensaios.ObterAgendaAsync();

            Ensaios.Clear();
            foreach (var e in agenda.Where(e => e.ClienteId == Cliente.Id)
                                    .OrderByDescending(e => e.DataHora))
                Ensaios.Add(e);

            SemEnsaios = Ensaios.Count == 0;
        }
        finally
        {
            Carregando = false;
        }
    }

    [RelayCommand]
    private Task AbrirEnsaioAsync(EnsaioResponse? ensaio) =>
        ensaio is null
            ? Task.CompletedTask
            : Shell.Current.GoToAsync("ensaio/detalhe",
                new Dictionary<string, object> { ["EnsaioId"] = ensaio.Id });

    [RelayCommand]
    private Task EditarAsync() =>
        Cliente is null
            ? Task.CompletedTask
            : Shell.Current.GoToAsync("cliente/novo",
                new Dictionary<string, object> { ["Cliente"] = Cliente });

    [RelayCommand]
    private Task AgendarEnsaioAsync() =>
        Cliente is null
            ? Task.CompletedTask
            : Shell.Current.GoToAsync("ensaio/novo",
                new Dictionary<string, object> { ["ClienteId"] = Cliente.Id });

    // Ações que só o celular oferece: ligar, conversar e escrever ao cliente
    // a partir da ficha, sem copiar o contato para outro aplicativo.
    [RelayCommand]
    private void Ligar()
    {
        var numero = Formatos.Digitos(Cliente?.Telefone);
        if (numero.Length > 0 && PhoneDialer.Default.IsSupported)
            PhoneDialer.Default.Open(numero);
    }

    [RelayCommand]
    private async Task AbrirWhatsAppAsync()
    {
        var numero = Formatos.Digitos(Cliente?.Telefone);
        if (numero.Length == 0) return;

        // Números nacionais recebem o código do país antes de compor o endereço.
        if (numero.Length <= 11) numero = "55" + numero;
        await Launcher.Default.OpenAsync(new Uri($"https://wa.me/{numero}"));
    }

    [RelayCommand]
    private async Task EnviarEmailAsync()
    {
        if (string.IsNullOrWhiteSpace(Cliente?.Email) || !Email.Default.IsComposeSupported)
            return;

        await Email.Default.ComposeAsync(new EmailMessage
        {
            To = [Cliente.Email]
        });
    }
}
