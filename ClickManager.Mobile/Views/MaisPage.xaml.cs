using ClickManager.Mobile.ViewModels;

namespace ClickManager.Mobile.Views;

public partial class MaisPage : ContentPage
{
    private readonly MaisViewModel _viewModel;

    public MaisPage(MaisViewModel viewModel)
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
