using CDML.Dominio.Cadastros;
using CDML.Dominio.Portal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Portal;

/// <summary>
/// v111, "Como foi a consulta?": tabela nova "portal_avaliacoes_da_consulta" (a migração só acrescenta; quem integra a gera). O
/// índice único no agendamento é a regra "uma resposta por consulta" no banco: dois envios ao mesmo tempo, um só grava.
/// </summary>
internal sealed class MapeamentoDaAvaliacaoDaConsulta : IEntityTypeConfiguration<AvaliacaoDaConsulta>
{
    public void Configure(EntityTypeBuilder<AvaliacaoDaConsulta> e)
    {
        e.ToTable("portal_avaliacoes_da_consulta");
        e.HasKey(a => a.Id);
        e.Property(a => a.Id).ValueGeneratedNever();
        e.Property(a => a.Comentario).HasMaxLength(AvaliacaoDaConsulta.ComentarioMaximo);
        e.Ignore(a => a.Pulou);
        e.HasOne<CDML.Dominio.Recepcao.Agendamento>().WithMany().HasForeignKey(a => a.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Contraparte>().WithMany().HasForeignKey(a => a.PacienteId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<CDML.Dominio.Faturamento.ProfissionalDaClinica>().WithMany().HasForeignKey(a => a.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(a => a.AgendamentoId).IsUnique();
        e.HasIndex(a => a.DataDaConsulta);
        e.HasIndex(a => a.PacienteId);
        CDML.Infraestrutura.Persistencia.Financeiro.Convencoes.AplicarPadroes(e);
    }
}
