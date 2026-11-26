using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ClickManager.Tests.Integration;

/// <summary>
/// O SQLite não ordena nem compara <see cref="DateTimeOffset"/> no servidor.
/// Só no ambiente de teste, as colunas desse tipo passam a ser gravadas como
/// inteiro (instante em UTC), preservando a ordenação. O modelo de produção,
/// usado com o PostgreSQL, não é alterado.
/// </summary>
internal sealed class AjusteModeloSqlite(ModelCustomizerDependencies dependencias)
    : RelationalModelCustomizer(dependencias)
{
    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        base.Customize(modelBuilder, context);

        foreach (var entidade in modelBuilder.Model.GetEntityTypes())
            foreach (var propriedade in entidade.GetProperties())
                if (propriedade.ClrType == typeof(DateTimeOffset) ||
                    propriedade.ClrType == typeof(DateTimeOffset?))
                    propriedade.SetValueConverter(new DateTimeOffsetToBinaryConverter());
    }
}
