using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Consultorio;

// Consultório v8: as duas tabelas novas (a migração entra na integração, não nesta frente).

/// <summary>
/// Os procedimentos marcados no atendimento. O balcão lê pelo agendamento; removido fica (Ativo falso). v109: o acrescentado pela
/// recepção não tem atendimento clínico (AtendimentoId nulo; migração: a coluna deixa de ser obrigatória, sem perder nada).
/// </summary>
internal sealed class MapeamentoDoProcedimentoNoAtendimento : IEntityTypeConfiguration<ProcedimentoNoAtendimento>
{
    public void Configure(EntityTypeBuilder<ProcedimentoNoAtendimento> b)
    {
        b.ToTable("ProcedimentosNosAtendimentos");
        b.HasKey(p => p.Id);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(p => p.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(p => p.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PrecoDoParticular>().WithMany().HasForeignKey(p => p.PrecoDoParticularId).OnDelete(DeleteBehavior.Restrict);
        b.Property(p => p.Codigo).HasMaxLength(20);
        b.Property(p => p.Descricao).HasMaxLength(PrecoDoParticular.DescricaoMaxima).IsRequired();
        b.Property(p => p.ValorUnitario).HasPrecision(12, 2);
        b.Property(p => p.Valor).HasPrecision(12, 2);
        b.Property(p => p.MarcadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(p => p.RemovidoPorNome).HasMaxLength(200);
        b.Property(p => p.MotivoDoValor).HasMaxLength(ProcedimentoNoAtendimento.MotivoMaximo);
        b.Property(p => p.MotivoDaRemocao).HasMaxLength(ProcedimentoNoAtendimento.MotivoMaximo);
        b.HasIndex(p => new { p.AgendamentoId, p.Ativo });
        b.HasIndex(p => p.AtendimentoId);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>A glicemia capilar medida no atendimento (prontuário).</summary>
internal sealed class MapeamentoDaGlicemiaNoAtendimento : IEntityTypeConfiguration<GlicemiaNoAtendimento>
{
    public void Configure(EntityTypeBuilder<GlicemiaNoAtendimento> b)
    {
        b.ToTable("GlicemiasNosAtendimentos");
        b.HasKey(g => g.Id);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(g => g.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(g => g.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.Property(g => g.MedidaPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(g => new { g.PacienteId, g.MedidaEm });
        Convencoes.AplicarPadroes(b);
    }
}
