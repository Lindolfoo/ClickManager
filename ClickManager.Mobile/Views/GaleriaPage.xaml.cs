using ClickManager.Mobile.ViewModels;

namespace ClickManager.Mobile.Views;

public partial class GaleriaPage : ContentPage
{
    private readonly GaleriaViewModel _viewModel;

    public GaleriaPage(GaleriaViewModel viewModel)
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
