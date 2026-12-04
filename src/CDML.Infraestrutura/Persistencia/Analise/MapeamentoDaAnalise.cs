using CDML.Dominio.Analise;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Analise;

/// <summary>
/// A meta de receita: uma por tipo e período (o índice único segura o duplo clique e duas pessoas ao mesmo tempo), com
/// versão (xmin) para a alteração concorrente. Dinheiro em numeric(14,2), instante em UTC (Convencoes do financeiro).
/// </summary>
internal sealed class MapeamentoDaMetaDeReceita : IEntityTypeConfiguration<MetaDeReceita>
{
    public void Configure(EntityTypeBuilder<MetaDeReceita> b)
    {
        b.ToTable("MetasDeReceita");
        b.HasKey(m => m.Id);
        b.Property(m => m.Tipo).HasConversion<int>();
        b.Property(m => m.DefinidaPorNome).HasMaxLength(200).IsRequired();
        b.Property(m => m.AlteradaPorNome).HasMaxLength(200);
        b.HasIndex(m => new { m.Tipo, m.Inicio }).IsUnique().HasDatabaseName("IX_MetasDeReceita_Tipo_Inicio");
        Convencoes.AplicarPadroes(b);
        Convencoes.Versionar(b);
    }
}

/// <summary>O histórico da meta: só acrescenta (o código nunca altera nem apaga uma linha).</summary>
internal sealed class MapeamentoDaAlteracaoDeMetaDeReceita : IEntityTypeConfiguration<AlteracaoDeMetaDeReceita>
{
    public void Configure(EntityTypeBuilder<AlteracaoDeMetaDeReceita> b)
    {
        b.ToTable("AlteracoesDeMetaDeReceita");
        b.HasKey(h => h.Id);
        b.Property(h => h.Motivo).HasMaxLength(MetaDeReceita.MotivoMaximo);
        b.Property(h => h.PorNome).HasMaxLength(200).IsRequired();
        b.HasOne<MetaDeReceita>().WithMany().HasForeignKey(h => h.MetaId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(h => new { h.MetaId, h.Em });
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>v111: as metas da clínica e por profissional: uma por mês e alvo (o índice único segura o duplo clique).</summary>
internal sealed class MapeamentoDaMetaDaClinica : IEntityTypeConfiguration<MetaDaClinica>
{
    public void Configure(EntityTypeBuilder<MetaDaClinica> b)
    {
        b.ToTable("MetasDaClinica");
        b.HasKey(m => m.Id);
        b.Property(m => m.OcupacaoMinima).HasPrecision(5, 1);
        b.Property(m => m.FaltaMaxima).HasPrecision(5, 1);
        b.Property(m => m.DefinidaPorNome).HasMaxLength(200).IsRequired();
        b.Property(m => m.AlteradaPorNome).HasMaxLength(200);
        b.Ignore(m => m.DaClinica);
        b.Ignore(m => m.Valores);
        b.HasIndex(m => new { m.Mes, m.AlvoId }).IsUnique().HasDatabaseName("IX_MetasDaClinica_Mes_AlvoId");
        Convencoes.AplicarPadroes(b);
        Convencoes.Versionar(b);
    }
}
