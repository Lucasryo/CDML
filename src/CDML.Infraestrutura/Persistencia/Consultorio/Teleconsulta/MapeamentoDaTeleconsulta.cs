using CDML.Dominio.Consultorio.Teleconsulta;
using CDML.Dominio.Recepcao;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Consultorio.Teleconsulta;

/// <summary>
/// v115: a teleconsulta do horário (uma por agendamento; índice único). Só o que a sala precisa: nenhum dado do paciente e
/// nenhuma gravação. Tabela nova (aditiva); a migração é gerada por quem integra. Versão (xmin) segura dois cliques ao mesmo tempo.
/// </summary>
internal sealed class MapeamentoDaTeleconsulta : IEntityTypeConfiguration<TeleconsultaDoAgendamento>
{
    public void Configure(EntityTypeBuilder<TeleconsultaDoAgendamento> e)
    {
        e.ToTable("TeleconsultasDosAgendamentos");
        e.HasKey(t => t.Id);
        e.Property(t => t.Id).ValueGeneratedNever();
        e.HasOne<Agendamento>().WithMany().HasForeignKey(t => t.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(t => t.AgendamentoId).IsUnique();
        e.Property(t => t.LinkExterno).HasMaxLength(TeleconsultaDoAgendamento.LinkMaximo);
        e.Property(t => t.VersaoDoAceite).HasMaxLength(TeleconsultaDoAgendamento.VersaoMaxima);
        e.Property(t => t.Sala).HasMaxLength(TeleconsultaDoAgendamento.SalaMaxima);
        e.Ignore(t => t.Aceita);
        e.Ignore(t => t.SalaAberta);
        CDML.Infraestrutura.Persistencia.Financeiro.Convencoes.Versionar(e);
        CDML.Infraestrutura.Persistencia.Financeiro.Convencoes.AplicarPadroes(e);
    }
}
