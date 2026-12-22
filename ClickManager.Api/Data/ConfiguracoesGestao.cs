using ClickManager.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClickManager.Api.Data;

internal sealed class DisponibilidadeConfig : IEntityTypeConfiguration<Disponibilidade>
{
    public void Configure(EntityTypeBuilder<Disponibilidade> b)
    {
        b.ToTable("disponibilidades");
        b.HasKey(d => d.Id);

        b.Property(d => d.Id).HasColumnName("id").ValueGeneratedOnAdd();
        b.Property(d => d.FotografoId).HasColumnName("fotografo_id");

        // O banco guarda o dia como SMALLINT de 0 (domingo) a 6 (sábado),
        // a mesma numeração de DayOfWeek.
        b.Property(d => d.DiaSemana).HasColumnName("dia_semana")
         .HasConversion(d => (short)d, v => (DayOfWeek)v);

        b.Property(d => d.HoraInicio).HasColumnName("hora_inicio");
        b.Property(d => d.HoraFim).HasColumnName("hora_fim");
        b.Property(d => d.Ativo).HasColumnName("ativo");

        b.HasOne<Fotografo>().WithMany()
         .HasForeignKey(d => d.FotografoId)
         .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(d => new { d.FotografoId, d.DiaSemana });
    }
}

internal sealed class ImagemPortfolioConfig : IEntityTypeConfiguration<ImagemPortfolio>
{
    public void Configure(EntityTypeBuilder<ImagemPortfolio> b)
    {
        b.ToTable("imagens_portfolio");
        b.HasKey(i => i.Id);

        b.Property(i => i.Id).HasColumnName("id").ValueGeneratedOnAdd();
        b.Property(i => i.FotografoId).HasColumnName("fotografo_id");
        b.Property(i => i.NomeArquivo).HasColumnName("nome_arquivo")
                                      .HasMaxLength(255).IsRequired();
        b.Property(i => i.Url).HasColumnName("url").HasMaxLength(500).IsRequired();
        b.Property(i => i.Ordem).HasColumnName("ordem");
        b.Property(i => i.TamanhoBytes).HasColumnName("tamanho_bytes");
        b.Property(i => i.TextoAlt).HasColumnName("texto_alt").HasMaxLength(300);
        b.Property(i => i.CriadoEm).HasColumnName("criado_em");

        b.HasOne<Fotografo>().WithMany()
         .HasForeignKey(i => i.FotografoId)
         .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(i => new { i.FotografoId, i.Ordem });
    }
}

internal sealed class LeadConfig : IEntityTypeConfiguration<Lead>
{
    public void Configure(EntityTypeBuilder<Lead> b)
    {
        b.ToTable("leads");
        b.HasKey(l => l.Id);

        b.Property(l => l.Id).HasColumnName("id").ValueGeneratedOnAdd();
        b.Property(l => l.Nome).HasColumnName("nome").HasMaxLength(150).IsRequired();
        b.Property(l => l.Email).HasColumnName("email").HasMaxLength(255).IsRequired();
        b.Property(l => l.Telefone).HasColumnName("telefone").HasMaxLength(20);
        b.Property(l => l.Plano).HasColumnName("plano");
        b.Property(l => l.Mensagem).HasColumnName("mensagem");
        b.Property(l => l.Convertido).HasColumnName("convertido");
        b.Property(l => l.CriadoEm).HasColumnName("criado_em");
    }
}
