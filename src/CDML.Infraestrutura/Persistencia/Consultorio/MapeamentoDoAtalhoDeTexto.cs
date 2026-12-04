using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Consultorio;

/// <summary>
/// O atalho de texto do profissional (v111): tabela nova "AtalhosDeTexto" (a migração só acrescenta). O atalho é único por
/// profissional (índice único); apagar o profissional não apaga em cascata (Restrict).
/// </summary>
internal sealed class MapeamentoDoAtalhoDeTexto : IEntityTypeConfiguration<AtalhoDeTexto>
{
    public void Configure(EntityTypeBuilder<AtalhoDeTexto> b)
    {
        b.ToTable("AtalhosDeTexto");
        b.HasKey(a => a.Id);
        b.Property(a => a.Id).ValueGeneratedNever();
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(a => a.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(a => a.Atalho).HasMaxLength(AtalhoDeTexto.AtalhoMaximo).IsRequired();
        b.Property(a => a.Texto).HasMaxLength(AtalhoDeTexto.TextoMaximo).IsRequired();
        b.HasIndex(a => new { a.ProfissionalId, a.Atalho }).IsUnique().HasDatabaseName("IX_AtalhosDeTexto_ProfissionalId_Atalho");
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}
