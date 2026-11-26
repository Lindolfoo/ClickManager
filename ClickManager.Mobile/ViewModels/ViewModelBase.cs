using CommunityToolkit.Mvvm.ComponentModel;

namespace ClickManager.Mobile.ViewModels;

/// <summary>Base dos modelos de visão, com os estados comuns a toda tela.</summary>
public abstract partial class ViewModelBase : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NaoEstaCarregando))]
    private bool _carregando;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemErro))]
    private string? _mensagemErro;
    [ObservableProperty] private bool _modoOffline;
    [ObservableProperty] private string _titulo = string.Empty;

    public bool NaoEstaCarregando => !Carregando;
    public bool TemErro => !string.IsNullOrWhiteSpace(MensagemErro);

    protected void LimparErro() => MensagemErro = null;
}
