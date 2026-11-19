using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

/// <summary>Tabela nova (rodada v13): LiberacoesDoPagamento, uma por agendamento. A migração é gerada na integração.</summary>
internal sealed class MapeamentoDaLiberacaoDoPagamento : IEntityTypeConfiguration<LiberacaoDoPagamento>
{
    public void Configure(EntityTypeBuilder<LiberacaoDoPagamento> b)
    {
        b.ToTable("LiberacoesDoPagamento");
        b.HasKey(l => l.Id);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(l => l.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(l => l.Motivo).HasMaxLength(LiberacaoDoPagamento.MotivoMaximo).IsRequired();
        b.Property(l => l.LiberadaPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(l => l.AgendamentoId).IsUnique();
        Convencoes.AplicarPadroes(b);
    }
}
