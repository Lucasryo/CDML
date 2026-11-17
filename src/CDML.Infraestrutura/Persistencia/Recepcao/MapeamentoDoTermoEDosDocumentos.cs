using CDML.Dominio.Cadastros;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

/// <summary>O aceite do termo de dados (LGPD) do paciente. Nada se apaga: revogar guarda quem e quando. Tabela nova: TermosDeDadosDosPacientes.</summary>
internal sealed class MapeamentoDoTermoDeDados : IEntityTypeConfiguration<TermoDeDadosDoPaciente>
{
    public void Configure(EntityTypeBuilder<TermoDeDadosDoPaciente> b)
    {
        b.ToTable("TermosDeDadosDosPacientes");
        b.HasKey(t => t.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(t => t.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.Property(t => t.VersaoDoTexto).HasMaxLength(20).IsRequired();
        b.Property(t => t.AceitoPorNome).HasMaxLength(200).IsRequired();
        b.Property(t => t.RevogadoPorNome).HasMaxLength(200);
        b.Ignore(t => t.Vigente);
        b.HasIndex(t => t.PacienteId);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>Os documentos administrativos do paciente (o arquivo fica na porta de arquivos). Tabela nova: DocumentosAdministrativosDosPacientes.</summary>
internal sealed class MapeamentoDoDocumentoAdministrativo : IEntityTypeConfiguration<DocumentoAdministrativoDoPaciente>
{
    public void Configure(EntityTypeBuilder<DocumentoAdministrativoDoPaciente> b)
    {
        b.ToTable("DocumentosAdministrativosDosPacientes");
        b.HasKey(d => d.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(d => d.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.Property(d => d.Tipo).HasConversion<int>();
        b.Property(d => d.Descricao).HasMaxLength(DocumentoAdministrativoDoPaciente.DescricaoMaxima);
        b.Property(d => d.ChaveDoArquivo).HasMaxLength(200).IsRequired();
        b.Property(d => d.NomeOriginal).HasMaxLength(DocumentoAdministrativoDoPaciente.NomeMaximo).IsRequired();
        b.Property(d => d.TipoDeConteudo).HasMaxLength(100).IsRequired();
        b.Property(d => d.Sha256).HasMaxLength(64).IsRequired();
        b.Property(d => d.EnviadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(d => d.RetiradoPorNome).HasMaxLength(200);
        b.Ignore(d => d.NaFicha);
        b.HasIndex(d => d.PacienteId);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}
