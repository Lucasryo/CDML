using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

internal sealed class MapeamentoDoItemDeEstoque : IEntityTypeConfiguration<ItemDeEstoque>
{
    public void Configure(EntityTypeBuilder<ItemDeEstoque> b)
    {
        b.ToTable("ItensDeEstoque");
        b.HasKey(i => i.Id);
        b.Property(i => i.Nome).HasMaxLength(ItemDeEstoque.NomeMaximo).IsRequired();
        b.Property(i => i.Unidade).HasMaxLength(ItemDeEstoque.UnidadeMaxima).IsRequired();
        b.Property(i => i.EstoqueMinimo).HasPrecision(12, 3);
        b.Property(i => i.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(i => i.Nome).IsUnique();
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoMovimentoDeEstoque : IEntityTypeConfiguration<MovimentoDeEstoque>
{
    public void Configure(EntityTypeBuilder<MovimentoDeEstoque> b)
    {
        b.ToTable("MovimentosDeEstoque");
        b.HasKey(m => m.Id);
        b.Property(m => m.Tipo).HasConversion<int>();
        b.Property(m => m.Quantidade).HasPrecision(12, 3);
        b.Property(m => m.Lote).HasMaxLength(40);
        b.Property(m => m.Documento).HasMaxLength(60);
        b.Property(m => m.Motivo).HasMaxLength(MovimentoDeEstoque.MotivoMaximo);
        b.Property(m => m.RegistradoPorNome).HasMaxLength(200).IsRequired();
        b.HasOne<ItemDeEstoque>().WithMany().HasForeignKey(m => m.ItemId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(m => m.FornecedorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(m => m.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(m => m.ItemId);
        b.HasIndex(m => m.AgendamentoId);
        b.HasIndex(m => m.EstornaId).IsUnique().HasFilter("\"EstornaId\" IS NOT NULL");
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoItemDoKit : IEntityTypeConfiguration<ItemDoKit>
{
    public void Configure(EntityTypeBuilder<ItemDoKit> b)
    {
        b.ToTable("ItensDosKits");
        b.HasKey(k => k.Id);
        b.Property(k => k.Tipo).HasConversion<int>();
        b.Property(k => k.CodigoDoProcedimento).HasMaxLength(10);
        b.Property(k => k.Quantidade).HasPrecision(12, 3);
        b.HasOne<ItemDeEstoque>().WithMany().HasForeignKey(k => k.ItemId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(k => new { k.Tipo, k.CodigoDoProcedimento });
        Convencoes.AplicarPadroes(b);
    }
}
