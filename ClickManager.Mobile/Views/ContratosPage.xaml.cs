using ClickManager.Mobile.ViewModels;

namespace ClickManager.Mobile.Views;

public partial class ContratosPage : ContentPage
{
    private readonly ContratosViewModel _viewModel;

    public ContratosPage(ContratosViewModel viewModel)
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
