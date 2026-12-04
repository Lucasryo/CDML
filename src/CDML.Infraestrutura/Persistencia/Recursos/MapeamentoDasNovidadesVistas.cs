using CDML.Dominio.Recursos;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recursos;

/// <summary>
/// v111: as novidades vistas, uma linha por pessoa e versão (o índice único segura o duplo clique). Só acrescenta.
/// </summary>
internal sealed class MapeamentoDaNovidadeVista : IEntityTypeConfiguration<NovidadeVista>
{
    public void Configure(EntityTypeBuilder<NovidadeVista> b)
    {
        b.ToTable("NovidadesVistas");
        b.HasKey(n => n.Id);
        b.Property(n => n.Versao).HasMaxLength(NovidadeVista.VersaoMaxima).IsRequired();
        b.HasIndex(n => new { n.UsuarioId, n.Versao }).IsUnique().HasDatabaseName("IX_NovidadesVistas_UsuarioId_Versao");
        Convencoes.AplicarPadroes(b);
    }
}
