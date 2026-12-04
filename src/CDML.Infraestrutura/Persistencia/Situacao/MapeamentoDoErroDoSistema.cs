using CDML.Dominio.Situacao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Situacao;

/// <summary>v113: a caixa de erros, uma linha por assinatura (o índice único agrupa). Nenhuma coluna de pessoa nem de texto livre.</summary>
internal sealed class MapeamentoDoErroDoSistema : IEntityTypeConfiguration<ErroDoSistema>
{
    public void Configure(EntityTypeBuilder<ErroDoSistema> b)
    {
        b.ToTable("ErrosDoSistema");
        b.HasKey(e => e.Id);
        b.Property(e => e.Assinatura).HasMaxLength(ErroDoSistema.AssinaturaMaxima).IsRequired();
        b.Property(e => e.Tipo).HasMaxLength(ErroDoSistema.TipoMaximo).IsRequired();
        b.Property(e => e.Local).HasMaxLength(ErroDoSistema.LocalMaximo).IsRequired();
        b.Property(e => e.Pilha).HasMaxLength(ErroDoSistema.PilhaMaxima).IsRequired();
        b.Property(e => e.Tela).HasMaxLength(ErroDoSistema.TelaMaxima).IsRequired();
        b.Property(e => e.Versao).HasMaxLength(ErroDoSistema.VersaoMaxima).IsRequired();
        b.Property(e => e.ResolvidoPor).HasMaxLength(ErroDoSistema.NomeMaximo);
        b.Ignore(e => e.Resolvido);
        b.HasIndex(e => e.Assinatura).IsUnique().HasDatabaseName("IX_ErrosDoSistema_Assinatura");
        b.HasIndex(e => e.UltimaVez).HasDatabaseName("IX_ErrosDoSistema_UltimaVez");
        // Marca de versão da linha (xmin, coluna de sistema do PostgreSQL: não cria coluna): dois gravadores somando na mesma linha
        // ao mesmo tempo não perdem contagem; o segundo relê e soma de novo. O nome não é "Versao" porque a entidade já tem a
        // versão do CDML com esse nome (por isso não usa Convencoes.Versionar).
        b.Property<uint>("VersaoDaLinha").HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
        Convencoes.AplicarPadroes(b);
    }
}
