using ClickManager.Mobile.ViewModels;

namespace ClickManager.Mobile.Views;

public partial class ClienteFormPage : ContentPage
{
    public ClienteFormPage(ClienteFormViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
