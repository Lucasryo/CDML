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

/// <summary>
/// O pedido de agendamento do portal (dono, 22/11/2026): tabela nova "portal_pedidos_de_agendamento" (migração só acrescenta).
/// A reserva do horário vem daqui (BloqueioDaAgenda.DaReserva), sem coluna na agenda. Versão (xmin) segura duas respostas ao
/// mesmo tempo (duas recepcionistas, ou a recepção e a tarefa de expirar).
/// </summary>
internal sealed class MapeamentoDoPedidoDeAgendamento : IEntityTypeConfiguration<PedidoDeAgendamento>
{
    public void Configure(EntityTypeBuilder<PedidoDeAgendamento> e)
    {
        e.ToTable("portal_pedidos_de_agendamento");
        e.HasKey(p => p.Id);
        e.Property(p => p.Id).ValueGeneratedNever();
        e.Property(p => p.CriadoPorNome).HasMaxLength(200).IsRequired();
        e.Property(p => p.RespondidoPorNome).HasMaxLength(200);
        e.Property(p => p.Motivo).HasMaxLength(PedidoDeAgendamento.MotivoMaximo);
        e.HasOne<Contraparte>().WithMany().HasForeignKey(p => p.PacienteId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<CDML.Dominio.Faturamento.ProfissionalDaClinica>().WithMany().HasForeignKey(p => p.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<CDML.Dominio.Recepcao.Agendamento>().WithMany().HasForeignKey(p => p.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(p => new { p.Situacao, p.ExpiraEm });
        e.HasIndex(p => p.PacienteId);
        e.HasIndex(p => new { p.ProfissionalId, p.Data });
        CDML.Infraestrutura.Persistencia.Financeiro.Convencoes.Versionar(e);
        CDML.Infraestrutura.Persistencia.Financeiro.Convencoes.AplicarPadroes(e);
    }
}

/// <summary>
/// A pré-consulta do portal (v111): tabela nova "portal_pre_consultas" (migração só acrescenta), uma por agendamento (índice
/// único). As respostas ficam em JSON numa coluna de texto com teto. Versão (xmin) segura dois salvamentos ao mesmo tempo.
/// </summary>
internal sealed class MapeamentoDaPreConsulta : IEntityTypeConfiguration<PreConsulta>
{
    public void Configure(EntityTypeBuilder<PreConsulta> e)
    {
        e.ToTable("portal_pre_consultas");
        e.HasKey(p => p.Id);
        e.Property(p => p.Id).ValueGeneratedNever();
        e.Property(p => p.Respostas).HasMaxLength(PreConsulta.RespostasMaximo).IsRequired();
        e.HasOne<CDML.Dominio.Recepcao.Agendamento>().WithMany().HasForeignKey(p => p.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Contraparte>().WithMany().HasForeignKey(p => p.PacienteId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(p => p.AgendamentoId).IsUnique();
        e.HasIndex(p => p.PacienteId);
        e.Ignore(p => p.Enviada);
        CDML.Infraestrutura.Persistencia.Financeiro.Convencoes.Versionar(e);
        CDML.Infraestrutura.Persistencia.Financeiro.Convencoes.AplicarPadroes(e);
    }
}
