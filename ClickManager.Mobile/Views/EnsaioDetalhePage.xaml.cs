using ClickManager.Mobile.ViewModels;

namespace ClickManager.Mobile.Views;

public partial class EnsaioDetalhePage : ContentPage
{
    private readonly EnsaioDetalheViewModel _viewModel;

    public EnsaioDetalhePage(EnsaioDetalheViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        // Na primeira abertura a carga já parte da troca do identificador;
        // ao voltar de uma edição, a tela relê o ensaio atualizado.
        if (_viewModel.Ensaio is not null)
            await _viewModel.CarregarCommand.ExecuteAsync(null);
    }
}
