using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

internal sealed class MapeamentoDaRegraDeRepasse : IEntityTypeConfiguration<RegraDeRepasse>
{
    public void Configure(EntityTypeBuilder<RegraDeRepasse> b)
    {
        b.ToTable("RegrasDeRepasse");
        b.HasKey(r => r.Id);
        b.Ignore(r => r.Especificidade);
        b.Property(r => r.CodigoDoProcedimento).HasMaxLength(10);
        b.Property(r => r.DescricaoDoProcedimento).HasMaxLength(150);
        b.Property(r => r.CriadaPorNome).HasMaxLength(200).IsRequired();
        b.Property(r => r.EncerradaPorNome).HasMaxLength(200);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(r => r.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(r => r.ConvenioId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(r => new { r.ProfissionalId, r.VigenteDe });
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoFechamentoDeRepasse : IEntityTypeConfiguration<FechamentoDeRepasse>
{
    /// <summary>Um fechamento por profissional e competência: o segundo envio (duplo clique, duas pessoas) é recusado no banco.</summary>
    public const string IndiceUmPorProfissionalEMes = "IX_FechamentosDeRepasse_UmPorProfissionalEMes";

    public void Configure(EntityTypeBuilder<FechamentoDeRepasse> b)
    {
        b.ToTable("FechamentosDeRepasse");
        b.HasKey(f => f.Id);
        b.Property(f => f.FechadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(f => f.EstornadoPorNome).HasMaxLength(200);
        b.Property(f => f.MotivoDoEstorno).HasMaxLength(500);
        b.Ignore(f => f.Vigente);
        b.HasMany(f => f.Itens).WithOne().HasForeignKey(i => i.FechamentoId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(f => f.Itens).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(f => f.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(f => f.ContraparteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Titulo>().WithMany().HasForeignKey(f => f.TituloId).OnDelete(DeleteBehavior.Restrict);
        // Só entre os que valem: o estornado fica guardado e não impede fechar a competência de novo.
        b.HasIndex(f => new { f.ProfissionalId, f.Ano, f.Mes }).IsUnique().HasFilter("\"EstornadoEm\" IS NULL").HasDatabaseName(IndiceUmPorProfissionalEMes);
        b.HasIndex(f => new { f.Ano, f.Mes });
        b.HasIndex(f => f.TituloId);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoItemDoFechamentoDeRepasse : IEntityTypeConfiguration<ItemDoFechamentoDeRepasse>
{
    /// <summary>O mesmo procedimento de uma guia não entra em dois fechamentos: nada se repassa duas vezes.</summary>
    public const string IndiceGuiaUmaVez = "IX_ItensDoFechamentoDeRepasse_GuiaUmaVez";

    public void Configure(EntityTypeBuilder<ItemDoFechamentoDeRepasse> b)
    {
        b.ToTable("ItensDoFechamentoDeRepasse");
        b.HasKey(i => i.Id);
        b.Property(i => i.CodigoDoProcedimento).HasMaxLength(10).IsRequired();
        b.Property(i => i.DescricaoDoProcedimento).HasMaxLength(150).IsRequired();
        b.HasOne<Guia>().WithMany().HasForeignKey(i => i.GuiaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<RegraDeRepasse>().WithMany().HasForeignKey(i => i.RegraId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(i => i.ConvenioId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(i => new { i.GuiaId, i.ItemDaGuiaId }).IsUnique().HasFilter("\"EstornadoEm\" IS NULL").HasDatabaseName(IndiceGuiaUmaVez);
        b.HasIndex(i => i.FechamentoId);
        Convencoes.AplicarPadroes(b);
    }
}
