using ClickManager.Mobile.ViewModels;

namespace ClickManager.Mobile.Views;

public partial class FinanceiroPage : ContentPage
{
    private readonly FinanceiroViewModel _viewModel;

    public FinanceiroPage(FinanceiroViewModel viewModel)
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
