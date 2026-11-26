using ClickManager.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Data;

/// <summary>
/// Contexto de dados da aplicação.
/// </summary>
/// <remarks>
/// <para>
/// O esquema do PostgreSQL é criado pelo script do banco, e não por migrações:
/// ele contém procedimentos armazenados, gatilhos e índices parciais que o
/// mapeador não gera. O papel deste contexto é, portanto, corresponder ao
/// esquema existente, e não defini-lo. Os nomes de tabela e de coluna são
/// declarados explicitamente nas configurações pela mesma razão — deixá-los a
/// cargo de uma convenção tornaria a correspondência implícita e frágil.
/// </para>
/// <para>
/// O contexto é registrado por requisição. Ele mantém rastreamento de
/// mudanças e não é seguro para uso concorrente, de modo que compartilhá-lo
/// entre requisições produziria a dependência cativa descrita no capítulo de
/// arquitetura.
/// </para>
/// </remarks>
public sealed class AppDbContext(DbContextOptions<AppDbContext> opcoes)
    : DbContext(opcoes)
{
    public DbSet<Fotografo> Fotografos => Set<Fotografo>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Ensaio> Ensaios => Set<Ensaio>();
    public DbSet<Contrato> Contratos => Set<Contrato>();
    public DbSet<Pagamento> Pagamentos => Set<Pagamento>();
    public DbSet<ImagemGaleria> ImagensGaleria => Set<ImagemGaleria>();
    public DbSet<Disponibilidade> Disponibilidades => Set<Disponibilidade>();
    public DbSet<ImagemPortfolio> ImagensPortfolio => Set<ImagemPortfolio>();
    public DbSet<Lead> Leads => Set<Lead>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // A trilha de auditoria não é mapeada de propósito. Ela é escrita
        // pelos gatilhos e lida por consulta administrativa direta; mapeá-la
        // criaria a expectativa de consultar e alterar o documento JSON pela
        // aplicação, o que o mapeamento não sustenta.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}
