using ClickManager.Api.Auth;
using ClickManager.Api.Data;
using ClickManager.Api.Infra;
using ClickManager.Api.Domain;
using ClickManager.Contracts.Enums;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace ClickManager.Tests.Integration;

/// <summary>
/// Sobe a aplicação em memória com banco efêmero, substituindo apenas o que é
/// externo ao processo.
/// </summary>
/// <remarks>
/// O banco é um SQLite em memória, e não o PostgreSQL de produção. A escolha
/// torna a suíte rápida e independente de infraestrutura, mas não é
/// equivalência total: tipos específicos do provedor, comportamento de
/// procedimentos armazenados e os gatilhos descritos no capítulo do banco de
/// dados continuam exigindo verificação contra uma instância real. A suíte
/// cobre o contrato da interface de programação; o banco tem a sua própria.
/// </remarks>
public sealed class FabricaDeTestes : WebApplicationFactory<Program>, IAsyncDisposable
{
    private SqliteConnection? _conexao;

    public EmailEmMemoria Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // A chave real não fica no repositório; o ambiente de teste usa a sua.
        builder.UseSetting("Jwt:Chave", FabricaToken.Opcoes.Chave);
        builder.UseSetting("ConnectionStrings:Principal", "Host=nao-usado-em-teste");
        builder.UseSetting("App:UrlPainel", "http://painel.teste");
        builder.UseSetting("LimiteDeTaxa:TentativasPorMinuto", "1000");

        builder.ConfigureServices(servicos =>
        {
            // Remove o registro do provedor de produção antes de inserir o de teste.
            var descritor = servicos.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));

            if (descritor is not null)
                servicos.Remove(descritor);

            // No EF Core 9+ o AddDbContext também registra a configuração do
            // provedor à parte; sem removê-la, Npgsql e SQLite coexistiriam.
            servicos.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();

            // A conexão é mantida aberta durante todo o teste: o SQLite em
            // memória descarta o banco assim que a última conexão se fecha.
            _conexao = new SqliteConnection("DataSource=:memory:");
            _conexao.Open();

            servicos.AddDbContext<AppDbContext>(opcoes => opcoes
                .UseSqlite(_conexao)
                .ReplaceService<IModelCustomizer, AjusteModeloSqlite>());

            // E-mails ficam em memória, para os testes lerem o link enviado.
            servicos.RemoveAll<IEnviadorEmail>();
            servicos.AddSingleton<IEnviadorEmail>(Emails);

            // Chave própria do ambiente de teste, independente do appsettings:
            // o token emitido por FabricaToken é validado com ela.
            var jwt = FabricaToken.Opcoes;
            servicos.RemoveAll<OpcoesJwt>();
            servicos.AddSingleton(jwt);
            servicos.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
            {
                o.TokenValidationParameters.IssuerSigningKey = jwt.ObterChave();
                o.TokenValidationParameters.ValidIssuer = jwt.Emissor;
                o.TokenValidationParameters.ValidAudience = jwt.Audiencia;
            });

            // Impede que um teste alcance o banco de desenvolvimento por
            // engano, falha que só aparece quando alguém perde dados reais.
            var provedor = servicos.BuildServiceProvider();
            using var escopo = provedor.CreateScope();
            var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            contexto.Database.EnsureCreated();
            SemeadorDeTestes.Semear(contexto);
        });
    }

    public HttpClient CriarClienteSemRedirecionamento() =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

    public override async ValueTask DisposeAsync()
    {
        if (_conexao is not null)
            await _conexao.DisposeAsync();

        await base.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}

internal static class SemeadorDeTestes
{
    /// <summary>
    /// Massa mínima e determinística. Dados aleatórios tornam a falha
    /// irreprodutível, que é o pior defeito que uma suíte pode ter.
    /// </summary>
    public static void Semear(AppDbContext contexto)
    {
        if (contexto.Ensaios.Any()) return;

        // O fotógrafo é o primeiro registro gravado e recebe o identificador 1,
        // que é o mesmo informado por TokenDeTeste nos casos de integração.
        var fotografo = new Fotografo(
            nome: "Fotógrafo de Teste",
            email: "teste@clickmanager.local",
            senhaHash: "$2a$11$resumo.de.teste.nao.corresponde.a.senha.real",
            plano: PlanoAssinatura.Profissional);

        contexto.Fotografos.Add(fotografo);
        contexto.SaveChanges();

        var cliente = new Cliente(
            fotografoId: fotografo.Id,
            nome: "Cliente de Teste",
            email: "cliente@exemplo.local",
            tipoEnsaio: "Ensaio externo");

        contexto.Clientes.Add(cliente);
        contexto.SaveChanges();

        // Datas fixas, e não relativas ao instante da execução: uma massa que
        // muda a cada rodada torna a falha irreprodutível.
        var referencia = new DateTimeOffset(2026, 3, 10, 14, 0, 0, TimeSpan.Zero);

        var quitado = new Ensaio(fotografo.Id, cliente.Id, "Ensaio quitado",
                                 referencia, 120, "Estúdio central", 1200m);

        var pendente = new Ensaio(fotografo.Id, cliente.Id, "Ensaio pendente",
                                  referencia.AddDays(7), 90, "Parque municipal", 800m);

        var parcial = new Ensaio(fotografo.Id, cliente.Id, "Ensaio parcial",
                                 referencia.AddDays(14), 60, null, 600m);

        contexto.Ensaios.AddRange(quitado, pendente, parcial);
        contexto.SaveChanges();

        // Três situações financeiras distintas, para que a classificação
        // derivada seja exercitada em todos os seus ramos.
        contexto.Pagamentos.AddRange(
            new Pagamento(quitado.Id, 1200m, MetodoPagamento.Pix, Guid.NewGuid()),
            new Pagamento(parcial.Id, 300m, MetodoPagamento.CartaoCredito, Guid.NewGuid()));

        contexto.Contratos.AddRange(
            new Contrato(quitado.Id, "CT-2026-0001"),
            new Contrato(pendente.Id, "CT-2026-0002"));

        contexto.SaveChanges();
    }
}
