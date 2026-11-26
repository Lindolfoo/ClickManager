using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using ClickManager.Mobile.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClickManager.Mobile.ViewModels;

/// <summary>Cadastro e edição de cliente, com os campos do formulário do painel.</summary>
[QueryProperty(nameof(Cliente), "Cliente")]
public partial class ClienteFormViewModel : ViewModelBase
{
    private readonly IClienteService _clientes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Editando))]
    private ClienteResponse? _cliente;

    [ObservableProperty] private string _nome = string.Empty;
    [ObservableProperty] private string? _email;
    [ObservableProperty] private string? _telefone;
    [ObservableProperty] private string? _tipoEnsaio;
    [ObservableProperty] private int _indiceStatus;

    public bool Editando => Cliente is not null;

    public IReadOnlyList<string> OpcoesStatus { get; } = ["Ativo", "Inativo", "Arquivado"];

    public IReadOnlyList<string> TiposSugeridos { get; } =
        ["Gestante", "Newborn", "Família", "Casamento", "Aniversário infantil",
         "Formatura", "Ensaio externo", "Corporativo"];

    public ClienteFormViewModel(IClienteService clientes)
    {
        _clientes = clientes;
        Titulo = "Novo cliente";
    }

    partial void OnClienteChanged(ClienteResponse? value)
    {
        if (value is null) return;

        Titulo = "Editar cliente";
        Nome = value.Nome;
        Email = value.Email;
        Telefone = value.Telefone;
        TipoEnsaio = value.TipoEnsaio;
        IndiceStatus = (int)value.Status;
    }

    [RelayCommand]
    private async Task EscolherTipoAsync()
    {
        var escolha = await Shell.Current.DisplayActionSheetAsync(
            "Tipo de ensaio", "Cancelar", null!, TiposSugeridos.ToArray());

        if (escolha is not null && escolha != "Cancelar")
            TipoEnsaio = escolha;
    }

    [RelayCommand]
    private async Task SalvarAsync()
    {
        LimparErro();

        if (Nome.Trim().Length < 2)
        {
            MensagemErro = "Informe o nome do cliente.";
            return;
        }

        if (!string.IsNullOrWhiteSpace(Email) && !Email.Contains('@', StringComparison.Ordinal))
        {
            MensagemErro = "O e-mail informado não parece válido.";
            return;
        }

        Carregando = true;
        try
        {
            Resultado<ClienteResponse> resultado;

            if (Cliente is null)
            {
                resultado = await _clientes.CriarAsync(new CriarClienteRequest
                {
                    Nome = Nome.Trim(),
                    Email = Vazio(Email),
                    Telefone = Vazio(Telefone),
                    TipoEnsaio = Vazio(TipoEnsaio)
                });
            }
            else
            {
                resultado = await _clientes.AlterarAsync(Cliente.Id, new AtualizarClienteRequest
                {
                    Nome = Nome.Trim(),
                    Email = Vazio(Email),
                    Telefone = Vazio(Telefone),
                    TipoEnsaio = Vazio(TipoEnsaio),
                    Status = (StatusCliente)IndiceStatus
                });
            }

            if (resultado is { Sucesso: true, Dados: not null })
            {
                // Devolve o cliente atualizado à ficha, que se recarrega com ele.
                await Shell.Current.GoToAsync("..",
                    new Dictionary<string, object> { ["Cliente"] = resultado.Dados });
                return;
            }

            MensagemErro = resultado.SemConexao
                ? "O cadastro de clientes exige conexão com a internet."
                : resultado.Erro;
        }
        finally
        {
            Carregando = false;
        }
    }

    private static string? Vazio(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
