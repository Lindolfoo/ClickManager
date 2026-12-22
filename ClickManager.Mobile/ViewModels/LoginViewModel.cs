using ClickManager.Mobile.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClickManager.Mobile.ViewModels;

public partial class LoginViewModel : ViewModelBase
{
    private readonly IAutenticacaoService _autenticacao;

    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _senha = string.Empty;
    [ObservableProperty] private bool _senhaVisivel;

    public LoginViewModel(IAutenticacaoService autenticacao)
    {
        _autenticacao = autenticacao;
        Titulo = "Click Manager";
    }

    [RelayCommand(CanExecute = nameof(PodeEntrar))]
    private async Task EntrarAsync()
    {
        LimparErro();
        Carregando = true;

        try
        {
            var resultado = await _autenticacao.EntrarAsync(Email, Senha);

            if (resultado.Sucesso)
            {
                Senha = string.Empty;
                await Shell.Current.GoToAsync("//inicio");
                return;
            }

            // Mensagem genérica de propósito: informar que o e-mail existe
            // permitiria enumerar contas cadastradas na plataforma.
            MensagemErro = resultado.SemConexao
                ? "Sem conexão. Verifique a internet e tente novamente."
                : "E-mail ou senha incorretos.";
        }
        finally
        {
            Carregando = false;
        }
    }

    private bool PodeEntrar() =>
        !Carregando &&
        !string.IsNullOrWhiteSpace(Email) &&
        Senha.Length >= 8;

    partial void OnEmailChanged(string value) => EntrarCommand.NotifyCanExecuteChanged();
    partial void OnSenhaChanged(string value) => EntrarCommand.NotifyCanExecuteChanged();

    [RelayCommand]
    private void AlternarVisibilidadeSenha() => SenhaVisivel = !SenhaVisivel;
}
