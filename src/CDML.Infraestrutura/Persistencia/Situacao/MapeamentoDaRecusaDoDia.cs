using CDML.Dominio.Situacao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Situacao;

/// <summary>
/// v114 (Bloco 3i): as recusas do sistema, uma linha por dia e assinatura (o índice único agrupa). Tabela nova, só acrescenta
/// (a migração é gerada na integração). Nenhuma coluna de pessoa: a frase é o modelo, sem nome nem número.
/// </summary>
internal sealed class MapeamentoDaRecusaDoDia : IEntityTypeConfiguration<RecusaDoDia>
{
    public void Configure(EntityTypeBuilder<RecusaDoDia> b)
    {
        b.ToTable("RecusasDoSistema");
        b.HasKey(r => r.Id);
        b.Property(r => r.Assinatura).HasMaxLength(RecusaDoDia.AssinaturaMaxima).IsRequired();
        b.Property(r => r.Motivo).HasMaxLength(RecusaDoDia.MotivoMaximo).IsRequired();
        b.Property(r => r.Frase).HasMaxLength(RecusaDoDia.FraseMaxima).IsRequired();
        b.Property(r => r.Campo).HasMaxLength(RecusaDoDia.CampoMaximo).IsRequired();
        b.Property(r => r.Operacao).HasMaxLength(RecusaDoDia.OperacaoMaxima).IsRequired();
        b.Property(r => r.Tela).HasMaxLength(RecusaDoDia.TelaMaxima).IsRequired();
        b.Property(r => r.Perfil).HasMaxLength(RecusaDoDia.PerfilMaximo).IsRequired();
        b.HasIndex(r => new { r.Dia, r.Assinatura }).IsUnique().HasDatabaseName("IX_RecusasDoSistema_Dia_Assinatura");
        // Marca de versão da linha (xmin, como na caixa de erros): dois gravadores somando na mesma linha não perdem contagem.
        b.Property<uint>("VersaoDaLinha").HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
        Convencoes.AplicarPadroes(b);
    }
}
