using ClickManager.Mobile.ViewModels;

namespace ClickManager.Mobile.Views;

public partial class DisponibilidadePage : ContentPage
{
    private readonly DisponibilidadeViewModel _viewModel;

    public DisponibilidadePage(DisponibilidadeViewModel viewModel)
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
