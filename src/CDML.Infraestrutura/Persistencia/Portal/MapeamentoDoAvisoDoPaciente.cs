using CDML.Dominio.Cadastros;
using CDML.Dominio.Portal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Portal;

/// <summary>
/// v111: os avisos do paciente pelo portal ("Cheguei", "Vou me atrasar"). Tabela nova "portal_avisos_do_paciente" (a migração só
/// acrescenta), uma linha por agendamento (índice único: um aviso de chegada por consulta, mesmo com dois toques ao mesmo tempo).
/// A versão (xmin) segura duas gravações juntas na mesma linha.
/// </summary>
internal sealed class MapeamentoDoAvisoDoPaciente : IEntityTypeConfiguration<AvisoDoPaciente>
{
    public void Configure(EntityTypeBuilder<AvisoDoPaciente> e)
    {
        e.ToTable("portal_avisos_do_paciente");
        e.HasKey(v => v.Id);
        e.Property(v => v.Id).ValueGeneratedNever();
        e.HasOne<CDML.Dominio.Recepcao.Agendamento>().WithMany().HasForeignKey(v => v.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Contraparte>().WithMany().HasForeignKey(v => v.PacienteId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(v => v.AgendamentoId).IsUnique();
        e.HasIndex(v => v.PacienteId);
        CDML.Infraestrutura.Persistencia.Financeiro.Convencoes.Versionar(e);
        CDML.Infraestrutura.Persistencia.Financeiro.Convencoes.AplicarPadroes(e);
    }
}
