using ClickManager.Mobile.Services;

namespace ClickManager.Mobile;

public partial class App : Application
{
    private readonly IAutenticacaoService _autenticacao;
    private readonly IFilaSincronizacao _fila;

    public App(IAutenticacaoService autenticacao, IFilaSincronizacao fila, ITemaService tema)
    {
        InitializeComponent();
        _autenticacao = autenticacao;
        _fila = fila;

        // Tema escolhido na aba Mais, reaplicado antes da primeira tela.
        tema.Restaurar();
    }

    // A partir do .NET 9 a janela inicial é criada aqui; a propriedade
    // MainPage ficou obsoleta e reprovaria a construção.
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var shell = new AppShell();

        // A guarda de rota roda quando o Shell termina de carregar: em
        // OnStart a navegação ainda não está pronta e o GoToAsync é ignorado.
        shell.Loaded += AoCarregarShell;
        return new Window(shell);
    }

    private async void AoCarregarShell(object? remetente, EventArgs e)
    {
        var shell = (Shell)remetente!;
        shell.Loaded -= AoCarregarShell;

        // Guarda de rota: sem sessão válida, a primeira tela é a de acesso.
        if (!await _autenticacao.SessaoValidaAsync())
        {
            await shell.GoToAsync("//login");
            return;
        }

        // Ao abrir com conexão, tenta esvaziar o que ficou pendente em campo.
        await _fila.ProcessarPendentesAsync();
    }

    protected override void OnResume()
    {
        base.OnResume();
        _ = _fila.ProcessarPendentesAsync();
    }
}
