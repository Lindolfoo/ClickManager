using ClickManager.Api.Auth;
using ClickManager.Api.Data;
using ClickManager.Api.Infra;
using ClickManager.Api.Domain;
using ClickManager.Contracts.Enums;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace ClickManager.Tests.Integration;

/// <summary>
/// Sobe a aplicação em memória com banco efêmero, substituindo apenas o que é
/// externo ao processo.
/// </summary>
/// <remarks>
/// O banco é um SQLite temporário, e não o PostgreSQL de produção. A escolha
/// torna a suíte rápida e independente de infraestrutura, mas não é
/// equivalência total: tipos específicos do provedor, comportamento de
/// procedimentos armazenados e os gatilhos descritos no capítulo do banco de
/// dados continuam exigindo verificação contra uma instância real. A suíte
/// cobre o contrato da interface de programação; o banco tem a sua própria.
/// Com a variável CM_TESTES_POSTGRES (conexão de superusuário de um servidor
/// descartável), a mesma suíte roda no PostgreSQL real, com o script e os
/// gatilhos de produção: cada fábrica cria e remove o próprio banco.
/// </remarks>
public sealed class FabricaDeTestes : WebApplicationFactory<Program>, IAsyncDisposable
{
    private static readonly string? ServidorPostgres = Environment.GetEnvironmentVariable("CM_TESTES_POSTGRES");

    private readonly string _banco = $"cm_teste_{Guid.NewGuid():N}";

    // Pasta própria: os testes gravam e apagam imagens, e não podem tocar nos
    // arquivos de desenvolvimento, cujos identificadores coincidiriam.
    private readonly string _pasta = Directory.CreateTempSubdirectory("cm-testes-").FullName;

    public static bool UsaPostgres => !string.IsNullOrEmpty(ServidorPostgres);

    public string PastaArmazenamento => Path.Combine(_pasta, "armazenamento");

    public EmailEmMemoria Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseContentRoot(_pasta);

        // A chave real não fica no repositório; o ambiente de teste usa a sua.
        builder.UseSetting("Jwt:Chave", FabricaToken.Opcoes.Chave);
        builder.UseSetting("ConnectionStrings:Principal",
            UsaPostgres ? CriarBancoPostgres() : "Host=nao-usado-em-teste");
        builder.UseSetting("App:UrlPainel", "http://painel.teste");
        builder.UseSetting("LimiteDeTaxa:TentativasPorMinuto", "1000");

        builder.ConfigureServices(servicos =>
        {
            if (!UsaPostgres)
                TrocarPorSqlite(servicos);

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
            if (!UsaPostgres)
                contexto.Database.EnsureCreated();
            SemeadorDeTestes.Semear(contexto);
        });
    }

    private void TrocarPorSqlite(IServiceCollection servicos)
    {
        // Remove o registro do provedor de produção antes de inserir o de teste.
        servicos.RemoveAll<DbContextOptions<AppDbContext>>();

        // No EF Core 9+ o AddDbContext também registra a configuração do
        // provedor à parte; sem removê-la, Npgsql e SQLite coexistiriam.
        servicos.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();

        // Em arquivo temporário, e não em memória: a fila de imagens grava em
        // segundo plano, e cada contexto precisa da própria conexão.
        var conexao = $"DataSource={Path.Combine(_pasta, "teste.db")};Pooling=False";

        servicos.AddDbContext<AppDbContext>(opcoes => opcoes
            .UseSqlite(conexao)
            .ReplaceService<IModelCustomizer, AjusteModeloSqlite>());
    }

    private string CriarBancoPostgres()
    {
        ExecutarNoPostgres(ServidorPostgres!, $"CREATE DATABASE {_banco}");

        foreach (var script in Scripts())
            ExecutarNoPostgres(ConexaoDoBanco, File.ReadAllText(script));

        return ConexaoDoBanco;
    }

    private string ConexaoDoBanco =>
        new NpgsqlConnectionStringBuilder(ServidorPostgres) { Database = _banco, MaxPoolSize = 20 }.ConnectionString;

    /// <summary>Executa de novo as migrações, sem o script principal.</summary>
    public void ReaplicarMigracoes()
    {
        foreach (var script in Scripts().Skip(1))
            ExecutarNoPostgres(ConexaoDoBanco, File.ReadAllText(script));
    }

    /// <summary>Os mesmos arquivos de produção: script principal e migrações, em ordem.</summary>
    private static IEnumerable<string> Scripts()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "database_clickmanager_schema.sql")))
            raiz = raiz.Parent;

        var pasta = raiz?.FullName ?? throw new InvalidOperationException("Script do banco não encontrado.");
        return Directory.GetFiles(Path.Combine(pasta, "database"), "*.sql")
            .Order(StringComparer.Ordinal)
            .Prepend(Path.Combine(pasta, "database_clickmanager_schema.sql"));
    }

    private static void ExecutarNoPostgres(string conexao, string sql)
    {
        // Sem pool: conexão ociosa impediria remover o banco no final.
        using var aberta = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(conexao) { Pooling = false }.ConnectionString);
        aberta.Open();
#pragma warning disable CA2100 // Texto fixo do repositório e nome gerado aqui; nada vem de usuário.
        using var comando = new NpgsqlCommand(sql, aberta);
#pragma warning restore CA2100
        comando.ExecuteNonQuery();
    }

    /// <summary>Token de uma conta existente, sem o custo de um login por teste.</summary>
    public string TokenDe(long fotografoId)
    {
        using var escopo = Services.CreateScope();
        return FabricaToken.Emitir(escopo.ServiceProvider.GetRequiredService<AppDbContext>()
            .Fotografos.AsNoTracking().Single(f => f.Id == fotografoId));
    }

    public HttpClient CriarClienteSemRedirecionamento() =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        if (UsaPostgres)
            ExecutarNoPostgres(ServidorPostgres!, $"DROP DATABASE IF EXISTS {_banco} WITH (FORCE)");

        Directory.Delete(_pasta, recursive: true);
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
