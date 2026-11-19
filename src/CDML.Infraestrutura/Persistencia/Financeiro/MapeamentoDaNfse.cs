using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

internal sealed class MapeamentoDaConfiguracaoDaNfse : IEntityTypeConfiguration<ConfiguracaoDaNfse>
{
    public void Configure(EntityTypeBuilder<ConfiguracaoDaNfse> b)
    {
        b.ToTable("ConfiguracaoDaNfse");
        b.HasKey(c => c.Id);
        b.Property(c => c.ItemDaListaDeServicos).HasMaxLength(6).IsRequired();
        b.Property(c => c.CodigoDeTributacaoMunicipal).HasMaxLength(20);
        b.Property(c => c.AliquotaDoIss).HasPrecision(5, 2);
        b.Property(c => c.Descricao).HasMaxLength(ConfiguracaoDaNfse.DescricaoMaxima).IsRequired();
        b.Property(c => c.AlteradaPorNome).HasMaxLength(200).IsRequired();
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaNotaFiscalDeServico : IEntityTypeConfiguration<NotaFiscalDeServico>
{
    /// <summary>Um recebimento tem uma nota só: preparar duas vezes não duplica.</summary>
    public const string IndiceUmaPorRecebimento = "IX_NotasFiscaisDeServico_UmaPorRecebimento";

    public void Configure(EntityTypeBuilder<NotaFiscalDeServico> b)
    {
        b.ToTable("NotasFiscaisDeServico");
        b.HasKey(n => n.Id);
        b.Property(n => n.Tomador).HasMaxLength(200).IsRequired();
        b.Property(n => n.CpfDoTomador).HasMaxLength(11);
        b.Property(n => n.Discriminacao).HasMaxLength(800).IsRequired();
        b.Property(n => n.ItemDaListaDeServicos).HasMaxLength(6).IsRequired();
        b.Property(n => n.AliquotaDoIss).HasPrecision(5, 2);
        b.Property(n => n.Situacao).HasConversion<int>();
        b.Property(n => n.Numero).HasMaxLength(20);
        b.Property(n => n.CodigoDeVerificacao).HasMaxLength(60);
        b.Property(n => n.EmitidaPorNome).HasMaxLength(200);
        b.Property(n => n.CanceladaPorNome).HasMaxLength(200);
        b.Property(n => n.MotivoDoCancelamento).HasMaxLength(NotaFiscalDeServico.MotivoMaximo);
        b.Property(n => n.CriadaPorNome).HasMaxLength(200).IsRequired();
        b.HasOne<Movimento>().WithMany().HasForeignKey(n => n.MovimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(n => n.TomadorId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(n => n.MovimentoId).IsUnique().HasDatabaseName(IndiceUmaPorRecebimento);
        b.HasIndex(n => new { n.Situacao, n.DataDoServico });
        Convencoes.AplicarPadroes(b);
    }
}
