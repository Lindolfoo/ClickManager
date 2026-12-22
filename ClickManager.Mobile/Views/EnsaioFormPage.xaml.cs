using ClickManager.Mobile.ViewModels;

namespace ClickManager.Mobile.Views;

public partial class EnsaioFormPage : ContentPage
{
    private readonly EnsaioFormViewModel _viewModel;

    public EnsaioFormPage(EnsaioFormViewModel viewModel)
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
