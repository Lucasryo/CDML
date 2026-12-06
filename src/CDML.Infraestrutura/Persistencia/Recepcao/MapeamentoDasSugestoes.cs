using CDML.Dominio.Recepcao;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

// O "A fazer agora" (docs/decisoes/acoes-sugeridas.md): as sugestões são calculadas; só a decisão de adiar, dispensar ou
// reabrir fica gravada, só acrescentando. A migração é gerada por quem integra.

internal sealed class MapeamentoDaDecisaoSobreSugestao : IEntityTypeConfiguration<DecisaoSobreSugestao>
{
    public void Configure(EntityTypeBuilder<DecisaoSobreSugestao> e)
    {
        e.ToTable("DecisoesSobreSugestoes"); // a Recepção usa PascalCase, como Agendamentos e OrcamentosDoParticular
        e.HasKey(d => d.Id);
        e.Property(d => d.Chave).HasMaxLength(DecisaoSobreSugestao.ChaveMaxima).IsRequired();
        e.Property(d => d.Motivo).HasMaxLength(DecisaoSobreSugestao.MotivoMaximo);
        e.Property(d => d.PorNome).HasMaxLength(200).IsRequired();
        e.HasIndex(d => new { d.Chave, d.Em });
    }
}
