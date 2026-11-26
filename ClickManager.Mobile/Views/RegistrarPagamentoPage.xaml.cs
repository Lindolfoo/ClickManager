using ClickManager.Mobile.ViewModels;

namespace ClickManager.Mobile.Views;

public partial class RegistrarPagamentoPage : ContentPage
{
    private readonly RegistrarPagamentoViewModel _viewModel;

    public RegistrarPagamentoPage(RegistrarPagamentoViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.CarregarCommand.ExecuteAsync(null);
    }
}
