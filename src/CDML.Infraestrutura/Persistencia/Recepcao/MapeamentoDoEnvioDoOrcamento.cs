using CDML.Dominio.Cadastros;
using CDML.Dominio.Recepcao;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

/// <summary>
/// O orçamento enviado ao portal (docs/decisoes/orcamento-aceito-no-portal.md). Tabela nova "portal_orcamentos_enviados" (a migração
/// só acrescenta). O token nunca é gravado: só o hash, com índice único. A versão (xmin) segura o aceite e a revogação ao mesmo tempo.
/// </summary>
internal sealed class MapeamentoDoEnvioDoOrcamento : IEntityTypeConfiguration<EnvioDoOrcamento>
{
    public void Configure(EntityTypeBuilder<EnvioDoOrcamento> e)
    {
        e.ToTable("portal_orcamentos_enviados");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).ValueGeneratedNever();
        e.Property(x => x.HashDoToken).HasMaxLength(64).IsRequired();
        e.Property(x => x.ItensCongelados).IsRequired();
        e.Property(x => x.Condicoes).HasMaxLength(OrcamentoDoParticular.ObservacaoMaxima);
        e.Property(x => x.TextoCongelado).IsRequired();
        e.Property(x => x.ImpressaoDoTexto).HasMaxLength(64).IsRequired();
        e.Property(x => x.EnviadoPorNome).HasMaxLength(200).IsRequired();
        e.Property(x => x.RevogadoPorNome).HasMaxLength(200);
        e.Property(x => x.MotivoDaRecusa).HasMaxLength(EnvioDoOrcamento.MotivoMaximo);
        e.Property(x => x.EnderecoDaDecisao).HasMaxLength(EnvioDoOrcamento.EnderecoMaximo);
        e.HasOne<OrcamentoDoParticular>().WithMany().HasForeignKey(x => x.OrcamentoId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Contraparte>().WithMany().HasForeignKey(x => x.PacienteId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => x.HashDoToken).IsUnique();
        e.HasIndex(x => x.OrcamentoId);
        e.HasIndex(x => x.PacienteId);
        e.Ignore(x => x.Revogado);
        e.Ignore(x => x.Decidido);
        e.Ignore(x => x.Passo);
        CDML.Infraestrutura.Persistencia.Financeiro.Convencoes.Versionar(e);
        CDML.Infraestrutura.Persistencia.Financeiro.Convencoes.AplicarPadroes(e);
    }
}
