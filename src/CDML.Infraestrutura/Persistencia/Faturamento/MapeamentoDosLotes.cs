using CDML.Dominio.Faturamento;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Faturamento;

internal sealed class MapeamentoDoLoteDeGuias : IEntityTypeConfiguration<LoteDeGuias>
{
    /// <summary>O número do lote é sequencial por convênio e nunca se repete (nem o de lote cancelado): o segundo envio é recusado no banco.</summary>
    public const string IndiceNumeroPorConvenio = "IX_LotesDeGuias_NumeroPorConvenio";

    /// <summary>O sequencial da transação TISS é único entre todas as mensagens geradas pela clínica.</summary>
    public const string IndiceSequencial = "IX_LotesDeGuias_Sequencial";

    public void Configure(EntityTypeBuilder<LoteDeGuias> b)
    {
        b.ToTable("LotesDeGuias");
        b.HasKey(l => l.Id);
        b.Ignore(l => l.Situacao);
        b.Property(l => l.VersaoTiss).HasMaxLength(7).IsRequired();
        b.Property(l => l.NomeDoArquivo).HasMaxLength(100).IsRequired();
        b.Property(l => l.Hash).HasMaxLength(32).IsRequired();
        b.Property(l => l.Arquivo).IsRequired();
        b.Property(l => l.GeradoPorNome).HasMaxLength(200).IsRequired();
        b.Property(l => l.Protocolo).HasMaxLength(40);
        b.Property(l => l.EntregaRegistradaPorNome).HasMaxLength(200);
        b.Property(l => l.CanceladoPorNome).HasMaxLength(200);
        b.Property(l => l.MotivoDoCancelamento).HasMaxLength(500);
        b.HasMany(l => l.Guias).WithOne().HasForeignKey(g => g.LoteId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(l => l.Guias).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(l => l.ConvenioId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(l => new { l.ConvenioId, l.Numero }).IsUnique().HasDatabaseName(IndiceNumeroPorConvenio);
        b.HasIndex(l => l.Sequencial).IsUnique().HasDatabaseName(IndiceSequencial);
        b.HasIndex(l => l.GeradoEm);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaGuiaDoLote : IEntityTypeConfiguration<GuiaDoLote>
{
    /// <summary>Uma guia em no máximo um lote que vale: o mesmo atendimento não vai duas vezes ao convênio. Lote cancelado libera a guia.</summary>
    public const string IndiceGuiaUmaVez = "IX_GuiasDosLotes_GuiaUmaVez";

    public void Configure(EntityTypeBuilder<GuiaDoLote> b)
    {
        b.ToTable("GuiasDosLotes");
        b.HasKey(g => g.Id);
        b.HasOne<Guia>().WithMany().HasForeignKey(g => g.GuiaId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(g => g.GuiaId).IsUnique().HasFilter("\"CanceladaEm\" IS NULL").HasDatabaseName(IndiceGuiaUmaVez);
        b.HasIndex(g => g.LoteId);
        Convencoes.AplicarPadroes(b);
    }
}
