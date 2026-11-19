using CDML.Dominio.Recepcao;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

// Os recados internos (para uma pessoa da equipe ou para todos) e quem leu. A migração é gerada por quem integra.

internal sealed class MapeamentoDoRecadoInterno : IEntityTypeConfiguration<RecadoInterno>
{
    public void Configure(EntityTypeBuilder<RecadoInterno> e)
    {
        e.ToTable("recepcao_recados_internos");
        e.HasKey(r => r.Id);
        e.Property(r => r.DeNome).HasMaxLength(120).IsRequired();
        e.Property(r => r.ParaNome).HasMaxLength(120);
        e.Property(r => r.Assunto).HasMaxLength(RecadoInterno.AssuntoMaximo).IsRequired();
        e.Property(r => r.Texto).HasMaxLength(RecadoInterno.TextoMaximo);
        e.HasIndex(r => new { r.ParaUsuarioId, r.EnviadoEm });
        e.HasIndex(r => new { r.ParaTodos, r.EnviadoEm });
        e.HasIndex(r => new { r.DeId, r.EnviadoEm });
    }
}

internal sealed class MapeamentoDaLeituraDeRecadoInterno : IEntityTypeConfiguration<LeituraDeRecadoInterno>
{
    public void Configure(EntityTypeBuilder<LeituraDeRecadoInterno> e)
    {
        e.ToTable("recepcao_recados_internos_leituras");
        e.HasKey(l => l.Id);
        e.HasIndex(l => new { l.RecadoId, l.UsuarioId }).IsUnique();
        e.HasOne<RecadoInterno>().WithMany().HasForeignKey(l => l.RecadoId).OnDelete(DeleteBehavior.Restrict);
    }
}
