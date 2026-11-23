using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Implantacao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Implantacao;

/// <summary>
/// De onde veio cada registro importado (importação da Amplimed, 23/11/2026). Sistema + tabela + id de lá é único: rodar a
/// importação de novo não duplica (e duas rodadas ao mesmo tempo esbarram no índice, não gravam em dobro).
/// </summary>
internal sealed class MapeamentoDaOrigemImportada : IEntityTypeConfiguration<OrigemImportada>
{
    public void Configure(EntityTypeBuilder<OrigemImportada> b)
    {
        b.ToTable("OrigensImportadas");
        b.HasKey(o => o.Id);
        b.Property(o => o.Sistema).HasMaxLength(OrigemImportada.SistemaMaximo).IsRequired();
        b.Property(o => o.Tabela).HasMaxLength(OrigemImportada.TabelaMaxima).IsRequired();
        b.Property(o => o.IdDeOrigem).HasMaxLength(OrigemImportada.IdDeOrigemMaximo).IsRequired();
        b.Property(o => o.Entidade).HasMaxLength(OrigemImportada.EntidadeMaxima).IsRequired();
        b.HasIndex(o => new { o.Sistema, o.Tabela, o.IdDeOrigem }).IsUnique();
        b.HasIndex(o => new { o.Entidade, o.IdNoCdml });
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>Os documentos clínicos importados (receita, documento, pedido de exame): só leitura, texto puro, por paciente.</summary>
internal sealed class MapeamentoDoDocumentoImportado : IEntityTypeConfiguration<DocumentoImportado>
{
    public void Configure(EntityTypeBuilder<DocumentoImportado> b)
    {
        b.ToTable("DocumentosImportados");
        b.HasKey(d => d.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(d => d.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(d => d.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(d => d.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(d => d.Tipo).HasConversion<int>();
        b.Property(d => d.Titulo).HasMaxLength(DocumentoImportado.TituloMaximo).IsRequired();
        b.Property(d => d.Texto).HasColumnType("text").IsRequired();
        b.Property(d => d.Sistema).HasMaxLength(DocumentoImportado.SistemaMaximo).IsRequired();
        b.Property(d => d.AutorNome).HasMaxLength(DocumentoImportado.AutorMaximo).IsRequired();
        b.HasIndex(d => new { d.PacienteId, d.Em });
        b.HasIndex(d => d.AtendimentoId);
        Convencoes.AplicarPadroes(b);
    }
}
