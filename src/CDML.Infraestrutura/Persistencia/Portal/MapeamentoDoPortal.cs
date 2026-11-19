using CDML.Dominio.Cadastros;
using CDML.Dominio.Portal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Portal;

// As tabelas do portal do paciente. O BancoCdml acha estas classes sozinho; a migração é gerada por quem integra.

internal sealed class MapeamentoDoAcessoDoPaciente : IEntityTypeConfiguration<AcessoDoPaciente>
{
    public void Configure(EntityTypeBuilder<AcessoDoPaciente> e)
    {
        e.ToTable("portal_acessos_pacientes");
        e.HasKey(a => a.Id);
        e.Property(a => a.Usuario).HasMaxLength(RegrasDoAcessoDoPaciente.TamanhoMaximoDoUsuario).IsRequired();
        e.HasIndex(a => a.Usuario).IsUnique();
        e.HasIndex(a => a.PacienteId).IsUnique();
        e.Property(a => a.HashDaSenha).HasMaxLength(200).IsRequired();
        e.Property(a => a.CriadoPor).HasMaxLength(120).IsRequired();
        e.HasOne<Contraparte>().WithMany().HasForeignKey(a => a.PacienteId).OnDelete(DeleteBehavior.Restrict);
    }
}
