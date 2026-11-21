using CDML.Dominio.Cadastros;
using CDML.Dominio.Crm;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Crm;

/// <summary>As etapas do funil do CRM (dado da clínica; o padrão nasce na primeira leitura).</summary>
internal sealed class MapeamentoDaEtapaDoFunil : IEntityTypeConfiguration<EtapaDoFunil>
{
    public void Configure(EntityTypeBuilder<EtapaDoFunil> b)
    {
        b.ToTable("EtapasDoFunil");
        b.HasKey(e => e.Id);
        b.Property(e => e.Nome).HasMaxLength(EtapaDoFunil.NomeMaximo).IsRequired();
        b.Property(e => e.Gatilho).HasConversion<int>();
        b.HasIndex(e => e.Ordem);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>Um contato do CRM: um por paciente (índice único parcial); os leads ficam sem paciente.</summary>
internal sealed class MapeamentoDoContatoDoCrm : IEntityTypeConfiguration<ContatoDoCrm>
{
    public void Configure(EntityTypeBuilder<ContatoDoCrm> b)
    {
        b.ToTable("ContatosDoCrm");
        b.HasKey(c => c.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(c => c.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<EtapaDoFunil>().WithMany().HasForeignKey(c => c.EtapaId).OnDelete(DeleteBehavior.Restrict);
        b.Property(c => c.Nome).HasMaxLength(ContatoDoCrm.NomeMaximo).IsRequired();
        b.Property(c => c.Telefone).HasMaxLength(ContatoDoCrm.TelefoneMaximo);
        b.Property(c => c.Email).HasMaxLength(ContatoDoCrm.EmailMaximo);
        b.Property(c => c.Origem).HasMaxLength(ContatoDoCrm.OrigemMaxima);
        b.Property(c => c.ResponsavelNome).HasMaxLength(150);
        b.Property(c => c.Observacao).HasMaxLength(ContatoDoCrm.ObservacaoMaxima);
        b.Property(c => c.Etiquetas).HasColumnType("text[]").IsRequired().HasDefaultValueSql("'{}'::text[]");
        b.Property(c => c.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(c => c.AlteradoPorNome).HasMaxLength(200);
        b.HasIndex(c => c.PacienteId).IsUnique().HasFilter("\"PacienteId\" IS NOT NULL");
        b.HasIndex(c => c.EtapaId);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>A linha do tempo do CRM. Os itens da agenda têm chave única por contato (entram uma vez só).</summary>
internal sealed class MapeamentoDaInteracaoDoCrm : IEntityTypeConfiguration<InteracaoDoCrm>
{
    public void Configure(EntityTypeBuilder<InteracaoDoCrm> b)
    {
        b.ToTable("InteracoesDoCrm");
        b.HasKey(i => i.Id);
        b.HasOne<ContatoDoCrm>().WithMany().HasForeignKey(i => i.ContatoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(i => i.Tipo).HasConversion<int>();
        b.Property(i => i.Texto).HasMaxLength(InteracaoDoCrm.TextoMaximo).IsRequired();
        b.Property(i => i.AutorNome).HasMaxLength(200).IsRequired();
        b.Property(i => i.Chave).HasMaxLength(80);
        b.Property(i => i.Envio).HasMaxLength(200);
        b.HasIndex(i => new { i.ContatoId, i.Em });
        b.HasIndex(i => new { i.ContatoId, i.Chave }).IsUnique().HasFilter("\"Chave\" IS NOT NULL");
        b.HasIndex(i => i.AgendamentoId);
        Convencoes.AplicarPadroes(b);
    }
}
