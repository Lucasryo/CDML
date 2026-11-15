using CDML.Dominio.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

/// <summary>Os ajustes de valor dos títulos (a glosa que abate o recebível, o recurso que devolve). Só acrescenta.</summary>
internal sealed class MapeamentoDoAjusteDeValorDoTitulo : IEntityTypeConfiguration<AjusteDeValorDoTitulo>
{
    public void Configure(EntityTypeBuilder<AjusteDeValorDoTitulo> b)
    {
        b.ToTable("AjustesDeValorDosTitulos");
        b.HasKey(a => a.Id);
        b.Property(a => a.Origem).HasMaxLength(30).IsRequired();
        b.Property(a => a.Motivo).HasMaxLength(AjusteDeValorDoTitulo.MaximoDoMotivo).IsRequired();
        b.Property(a => a.FeitoPorNome).HasMaxLength(200).IsRequired();
        b.HasOne<Titulo>().WithMany().HasForeignKey(a => a.TituloId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Parcela>().WithMany().HasForeignKey(a => a.ParcelaId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(a => a.TituloId);
        b.HasIndex(a => a.Competencia);
        b.HasIndex(a => a.ReferenciaId);
        Convencoes.AplicarPadroes(b);
    }
}
