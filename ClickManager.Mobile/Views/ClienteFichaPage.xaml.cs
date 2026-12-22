using ClickManager.Mobile.ViewModels;

namespace ClickManager.Mobile.Views;

public partial class ClienteFichaPage : ContentPage
{
    public ClienteFichaPage(ClienteFichaViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
