using ClickManager.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClickManager.Api.Data;

/// <summary>
/// Correspondência entre o modelo de domínio e o esquema do banco.
/// </summary>
/// <remarks>
/// Os nomes são declarados um a um, em vez de derivados por convenção. A
/// escolha é deliberada: o esquema é criado pelo script, e uma convenção que
/// deixasse de bater com ele produziria erro apenas na primeira consulta à
/// tabela afetada, possivelmente em produção.
/// </remarks>
internal sealed class FotografoConfig : IEntityTypeConfiguration<Fotografo>
{
    public void Configure(EntityTypeBuilder<Fotografo> b)
    {
        b.ToTable("fotografos");
        b.HasKey(f => f.Id);

        b.Property(f => f.Id).HasColumnName("id").ValueGeneratedOnAdd();
        b.Property(f => f.Nome).HasColumnName("nome").HasMaxLength(150).IsRequired();

        // O banco declara a coluna como CITEXT: a comparação sem distinção de
        // maiúsculas é garantida pelo servidor, e não pela aplicação.
        b.Property(f => f.Email).HasColumnName("email").HasMaxLength(255).IsRequired();

        b.Property(f => f.SenhaHash).HasColumnName("senha_hash")
                                    .HasMaxLength(255).IsRequired();
        b.Property(f => f.Telefone).HasColumnName("telefone").HasMaxLength(20);
        b.Property(f => f.Instagram).HasColumnName("instagram").HasMaxLength(100);
        b.Property(f => f.Bio).HasColumnName("bio");
        b.Property(f => f.PlanoAtivo).HasColumnName("plano_ativo");
        b.Property(f => f.ExpiracaoGaleriaDias).HasColumnName("expiracao_galeria_dias");
        b.Property(f => f.FotoUrl).HasColumnName("foto_url").HasMaxLength(500);
        b.Property(f => f.BannerPreset).HasColumnName("banner_preset").HasMaxLength(20);
        b.Property(f => f.BannerUrl).HasColumnName("banner_url").HasMaxLength(500);
        b.Property(f => f.TokenResetHash).HasColumnName("token_reset_hash").HasMaxLength(255);
        b.Property(f => f.TokenResetExpiraEm).HasColumnName("token_reset_expira_em");
        b.Property(f => f.CriadoEm).HasColumnName("criado_em");
        b.Property(f => f.AtualizadoEm).HasColumnName("atualizado_em");

        b.HasIndex(f => f.Email).IsUnique();

        b.HasMany(f => f.Clientes).WithOne()
         .HasForeignKey(c => c.FotografoId)
         .OnDelete(DeleteBehavior.Cascade);

        b.Navigation(f => f.Clientes)
         .HasField("_clientes").UsePropertyAccessMode(PropertyAccessMode.Field);

        b.HasMany(f => f.Ensaios).WithOne()
         .HasForeignKey(e => e.FotografoId)
         .OnDelete(DeleteBehavior.Cascade);

        b.Navigation(f => f.Ensaios)
         .HasField("_ensaios").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ClienteConfig : IEntityTypeConfiguration<Cliente>
{
    public void Configure(EntityTypeBuilder<Cliente> b)
    {
        b.ToTable("clientes");
        b.HasKey(c => c.Id);

        b.Property(c => c.Id).HasColumnName("id").ValueGeneratedOnAdd();
        b.Property(c => c.FotografoId).HasColumnName("fotografo_id");
        b.Property(c => c.Nome).HasColumnName("nome").HasMaxLength(150).IsRequired();
        b.Property(c => c.Email).HasColumnName("email").HasMaxLength(255);
        b.Property(c => c.Telefone).HasColumnName("telefone").HasMaxLength(20);
        b.Property(c => c.TipoEnsaio).HasColumnName("tipo_ensaio").HasMaxLength(40);
        b.Property(c => c.Status).HasColumnName("status");
        b.Property(c => c.Observacoes).HasColumnName("observacoes");
        b.Property(c => c.CriadoEm).HasColumnName("criado_em");
        b.Property(c => c.AtualizadoEm).HasColumnName("atualizado_em");

        // Unicidade por fotógrafo, e não global: o mesmo cliente pode ser
        // atendido por profissionais diferentes.
        b.HasIndex(c => new { c.FotografoId, c.Email }).IsUnique();
        b.HasIndex(c => c.FotografoId);
    }
}

internal sealed class EnsaioConfig : IEntityTypeConfiguration<Ensaio>
{
    public void Configure(EntityTypeBuilder<Ensaio> b)
    {
        b.ToTable("ensaios");
        b.HasKey(e => e.Id);

        b.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
        b.Property(e => e.FotografoId).HasColumnName("fotografo_id");
        b.Property(e => e.ClienteId).HasColumnName("cliente_id");
        b.Property(e => e.Titulo).HasColumnName("titulo").HasMaxLength(150).IsRequired();
        b.Property(e => e.DataHora).HasColumnName("data_hora");
        b.Property(e => e.DuracaoMinutos).HasColumnName("duracao_min");
        b.Property(e => e.Local).HasColumnName("local").HasMaxLength(200);
        b.Property(e => e.Valor).HasColumnName("valor").HasPrecision(10, 2);
        b.Property(e => e.Status).HasColumnName("status");
        b.Property(e => e.MotivoCancelamento).HasColumnName("motivo_cancel");
        b.Property(e => e.GaleriaToken).HasColumnName("galeria_token").HasMaxLength(64);
        b.Property(e => e.GaleriaTokenExpiraEm).HasColumnName("galeria_token_expira_em");
        b.Property(e => e.AtualizadoEm).HasColumnName("atualizado_em");

        // Propriedades derivadas: existem no domínio e não têm coluna. Sem
        // esta declaração o mapeador tentaria persistir o valor calculado, e
        // a situação financeira poderia divergir da soma real dos pagamentos
        // — precisamente o defeito que derivá-las evita.
        b.Ignore(e => e.TotalPago);
        b.Ignore(e => e.SaldoDevedor);
        b.Ignore(e => e.SituacaoFinanceira);

        b.HasOne(e => e.Cliente).WithMany()
         .HasForeignKey(e => e.ClienteId)
         .OnDelete(DeleteBehavior.Restrict);

        // Um para um: cada ensaio gera no máximo um contrato.
        b.HasOne(e => e.Contrato).WithOne()
         .HasForeignKey<Contrato>(c => c.EnsaioId)
         .OnDelete(DeleteBehavior.Cascade);

        // A coleção é privada no domínio; o mapeador acessa o campo de apoio,
        // e não a propriedade somente de leitura que a expõe.
        b.HasMany(e => e.Pagamentos).WithOne()
         .HasForeignKey(p => p.EnsaioId)
         .OnDelete(DeleteBehavior.Cascade);

        b.Navigation(e => e.Pagamentos)
         .HasField("_pagamentos").UsePropertyAccessMode(PropertyAccessMode.Field);

        // O índice parcial que atende a agenda é criado pelo script do banco,
        // com a cláusula de exclusão dos cancelados. Aqui fica apenas o índice
        // equivalente sem filtro, suficiente para o banco efêmero da suíte.
        b.HasIndex(e => new { e.FotografoId, e.DataHora });
    }
}

internal sealed class ContratoConfig : IEntityTypeConfiguration<Contrato>
{
    public void Configure(EntityTypeBuilder<Contrato> b)
    {
        b.ToTable("contratos");
        b.HasKey(c => c.Id);

        b.Property(c => c.Id).HasColumnName("id").ValueGeneratedOnAdd();
        b.Property(c => c.EnsaioId).HasColumnName("ensaio_id");
        b.Property(c => c.Numero).HasColumnName("numero").HasMaxLength(20).IsRequired();
        b.Property(c => c.Conteudo).HasColumnName("conteudo");
        b.Property(c => c.Status).HasColumnName("status");
        b.Property(c => c.DataAssinatura).HasColumnName("data_assinatura");
        b.Property(c => c.CriadoEm).HasColumnName("criado_em");

        b.HasIndex(c => c.Numero).IsUnique();
        b.HasIndex(c => c.EnsaioId).IsUnique();
    }
}

internal sealed class PagamentoConfig : IEntityTypeConfiguration<Pagamento>
{
    public void Configure(EntityTypeBuilder<Pagamento> b)
    {
        b.ToTable("pagamentos");
        b.HasKey(p => p.Id);

        b.Property(p => p.Id).HasColumnName("id").ValueGeneratedOnAdd();
        b.Property(p => p.EnsaioId).HasColumnName("ensaio_id");
        b.Property(p => p.Valor).HasColumnName("valor").HasPrecision(10, 2);
        b.Property(p => p.Metodo).HasColumnName("metodo");
        b.Property(p => p.Status).HasColumnName("status");
        b.Property(p => p.DataPagamento).HasColumnName("data_pagamento");
        b.Property(p => p.ChaveIdempotencia).HasColumnName("chave_idem");

        // A unicidade da chave de idempotência é o que impede que o reenvio
        // da fila do aplicativo móvel lance o mesmo pagamento duas vezes.
        b.HasIndex(p => p.ChaveIdempotencia).IsUnique();
        b.HasIndex(p => p.EnsaioId);
    }
}

internal sealed class ImagemGaleriaConfig : IEntityTypeConfiguration<ImagemGaleria>
{
    public void Configure(EntityTypeBuilder<ImagemGaleria> b)
    {
        b.ToTable("imagens_galeria");
        b.HasKey(i => i.Id);

        b.Property(i => i.Id).HasColumnName("id").ValueGeneratedOnAdd();
        b.Property(i => i.EnsaioId).HasColumnName("ensaio_id");
        b.Property(i => i.NomeArquivo).HasColumnName("nome_arquivo")
                                      .HasMaxLength(255).IsRequired();
        b.Property(i => i.Url).HasColumnName("url").HasMaxLength(500).IsRequired();
        b.Property(i => i.Ordem).HasColumnName("ordem");
        b.Property(i => i.TamanhoBytes).HasColumnName("tamanho_bytes");
        b.Property(i => i.TextoAlt).HasColumnName("texto_alt").HasMaxLength(300);
        b.Property(i => i.CriadoEm).HasColumnName("criado_em");

        b.HasOne<Ensaio>().WithMany()
         .HasForeignKey(i => i.EnsaioId)
         .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(i => new { i.EnsaioId, i.Ordem });
    }
}
