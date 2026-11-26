using System.Globalization;
using ClickManager.Mobile.Services;
using ClickManager.Mobile.Storage;
using ClickManager.Mobile.ViewModels;
using ClickManager.Mobile.Views;
using Microsoft.Extensions.Logging;

namespace ClickManager.Mobile;

public static class MauiProgram
{
    // Em produção este valor vem da configuração de compilação.
    private const string EnderecoApi = "http://10.0.2.2:5000/";

    public static MauiApp CreateMauiApp()
    {
        // O aplicativo é só em português: datas ("sáb", "28/11") e valores
        // ("R$ 1.200,00") seguem o padrão brasileiro mesmo em aparelho
        // configurado em outro idioma.
        var portugues = new CultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = portugues;
        CultureInfo.DefaultThreadCurrentUICulture = portugues;
        CultureInfo.CurrentCulture = portugues;
        CultureInfo.CurrentUICulture = portugues;

        var builder = MauiApp.CreateBuilder();

        // Mesmas fontes do painel web: Sora para o texto, DM Mono para valores.
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fontes =>
            {
                fontes.AddFont("Sora.ttf", "Sora");
                fontes.AddFont("DMMono-Regular.ttf", "DMMono");
                fontes.AddFont("DMMono-Medium.ttf", "DMMonoMedium");
                // Ícones do menu do painel (Bootstrap Icons, licença MIT).
                fontes.AddFont("BootstrapIcons.ttf", "BootstrapIcons");
            });

        // ─── Infraestrutura ────────────────────────────────────────────────
        builder.Services.AddSingleton<ICofreToken, CofreToken>();
        builder.Services.AddSingleton<IBancoLocal, BancoLocal>();
        builder.Services.AddSingleton<IConectividade, ConectividadeAdapter>();
        builder.Services.AddSingleton<IFilaSincronizacao, FilaSincronizacao>();

        // O manipulador injeta o token em toda requisição; nenhuma tela precisa
        // conhecer o cabeçalho de autorização.
        builder.Services.AddTransient<TokenHandler>();
        builder.Services
               .AddHttpClient<IApiClient, ApiClient>(c =>
               {
                   c.BaseAddress = new Uri(EnderecoApi);
                   c.Timeout = TimeSpan.FromSeconds(30);
               })
               .AddHttpMessageHandler<TokenHandler>();

        // ─── Serviços de domínio ───────────────────────────────────────────
        builder.Services.AddSingleton<IAutenticacaoService, AutenticacaoService>();
        builder.Services.AddSingleton<IEnsaioService, EnsaioService>();
        builder.Services.AddSingleton<IClienteService, ClienteService>();
        builder.Services.AddSingleton<IPagamentoService, PagamentoService>();
        builder.Services.AddSingleton<IGaleriaService, GaleriaService>();
        builder.Services.AddSingleton<IContratoService, ContratoService>();
        builder.Services.AddSingleton<IPortfolioService, PortfolioService>();
        builder.Services.AddSingleton<IDisponibilidadeService, DisponibilidadeService>();
        builder.Services.AddSingleton<IPerfilService, PerfilService>();
        builder.Services.AddSingleton<ITemaService, TemaService>();

        // ─── Telas e seus modelos de visão ────────────────────────────────
        builder.Services.AddTransient<LoginPage>();
        builder.Services.AddTransient<LoginViewModel>();
        builder.Services.AddTransient<InicioPage>();
        builder.Services.AddTransient<InicioViewModel>();
        builder.Services.AddTransient<AgendaPage>();
        builder.Services.AddTransient<AgendaViewModel>();
        builder.Services.AddTransient<EnsaioDetalhePage>();
        builder.Services.AddTransient<EnsaioDetalheViewModel>();
        builder.Services.AddTransient<EnsaioFormPage>();
        builder.Services.AddTransient<EnsaioFormViewModel>();
        builder.Services.AddTransient<ClientesPage>();
        builder.Services.AddTransient<ClientesViewModel>();
        builder.Services.AddTransient<ClienteFichaPage>();
        builder.Services.AddTransient<ClienteFichaViewModel>();
        builder.Services.AddTransient<ClienteFormPage>();
        builder.Services.AddTransient<ClienteFormViewModel>();
        builder.Services.AddTransient<FinanceiroPage>();
        builder.Services.AddTransient<FinanceiroViewModel>();
        builder.Services.AddTransient<RegistrarPagamentoPage>();
        builder.Services.AddTransient<RegistrarPagamentoViewModel>();
        builder.Services.AddTransient<ContratosPage>();
        builder.Services.AddTransient<ContratosViewModel>();
        builder.Services.AddTransient<GaleriaPage>();
        builder.Services.AddTransient<GaleriaViewModel>();
        builder.Services.AddTransient<PortfolioPage>();
        builder.Services.AddTransient<PortfolioViewModel>();
        builder.Services.AddTransient<DisponibilidadePage>();
        builder.Services.AddTransient<DisponibilidadeViewModel>();
        builder.Services.AddTransient<PerfilPage>();
        builder.Services.AddTransient<PerfilViewModel>();
        builder.Services.AddTransient<MaisPage>();
        builder.Services.AddTransient<MaisViewModel>();

#if DEBUG
        builder.Logging.AddDebug();
#endif
        return builder.Build();
    }
}
