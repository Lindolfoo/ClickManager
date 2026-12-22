using ClickManager.Mobile.Views;

namespace ClickManager.Mobile;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();

        // Telas empilhadas sobre as abas (Figura 13).
        Routing.RegisterRoute("ensaio/detalhe", typeof(EnsaioDetalhePage));
        Routing.RegisterRoute("ensaio/novo", typeof(EnsaioFormPage));
        Routing.RegisterRoute("ensaio/galeria", typeof(GaleriaPage));
        Routing.RegisterRoute("cliente/ficha", typeof(ClienteFichaPage));
        Routing.RegisterRoute("cliente/novo", typeof(ClienteFormPage));
        Routing.RegisterRoute("pagamento/registrar", typeof(RegistrarPagamentoPage));
        Routing.RegisterRoute("contratos", typeof(ContratosPage));
        Routing.RegisterRoute("portfolio", typeof(PortfolioPage));
        Routing.RegisterRoute("disponibilidade", typeof(DisponibilidadePage));
        Routing.RegisterRoute("perfil", typeof(PerfilPage));
    }
}
