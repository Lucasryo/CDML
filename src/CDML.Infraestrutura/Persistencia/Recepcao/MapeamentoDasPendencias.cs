using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

/// <summary>O livro de recados. Nada se apaga: resolvido guarda o desfecho; cada passo é um andamento.</summary>
internal sealed class MapeamentoDoRecado : IEntityTypeConfiguration<Recado>
{
    public void Configure(EntityTypeBuilder<Recado> b)
    {
        b.ToTable("Recados");
        b.HasKey(r => r.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(r => r.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(r => r.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(r => r.DeQuem).HasMaxLength(Recado.DeQuemMaximo);
        b.Property(r => r.Telefone).HasMaxLength(Recado.TelefoneMaximo);
        b.Property(r => r.Assunto).HasMaxLength(Recado.AssuntoMaximo).IsRequired();
        b.Property(r => r.Texto).HasMaxLength(Recado.TextoMaximo);
        b.Property(r => r.Destino).HasConversion<int>();
        b.Property(r => r.Urgencia).HasConversion<int>();
        b.Property(r => r.Situacao).HasConversion<int>();
        b.Property(r => r.AnotadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(r => r.ResolvidoPorNome).HasMaxLength(200);
        b.Property(r => r.Desfecho).HasMaxLength(Recado.DesfechoMaximo);
        b.HasIndex(r => r.Situacao).HasFilter("\"Situacao\" <> 3");
        b.HasIndex(r => r.PacienteId);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoAndamentoDoRecado : IEntityTypeConfiguration<AndamentoDoRecado>
{
    public void Configure(EntityTypeBuilder<AndamentoDoRecado> b)
    {
        b.ToTable("AndamentosDosRecados");
        b.HasKey(a => a.Id);
        b.HasOne<Recado>().WithMany().HasForeignKey(a => a.RecadoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(a => a.Tipo).HasConversion<int>();
        b.Property(a => a.Meio).HasConversion<int?>();
        b.Property(a => a.Texto).HasMaxLength(Recado.TextoMaximo).IsRequired();
        b.Property(a => a.PorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(a => a.RecadoId);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>Os retornos devidos. "Marcado" não se grava (é lido da agenda); dispensado guarda o motivo.</summary>
internal sealed class MapeamentoDoRetornoDevido : IEntityTypeConfiguration<RetornoDevido>
{
    public void Configure(EntityTypeBuilder<RetornoDevido> b)
    {
        b.ToTable("RetornosDevidos");
        b.HasKey(r => r.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(r => r.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(r => r.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(r => r.PedidoPorProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(r => r.AgendamentoDeOrigemId).OnDelete(DeleteBehavior.Restrict);
        b.Property(r => r.Especialidade).HasMaxLength(TipoDeAtendimentoDaAgenda.EspecialidadeMaxima);
        b.Property(r => r.Origem).HasConversion<int>();
        b.Property(r => r.Situacao).HasConversion<int>();
        b.Property(r => r.Orientacao).HasMaxLength(RetornoDevido.OrientacaoMaxima);
        b.Property(r => r.UltimoContatoResumo).HasMaxLength(200);
        b.Property(r => r.DispensadoPorNome).HasMaxLength(200);
        b.Property(r => r.MotivoDaDispensa).HasMaxLength(RetornoDevido.MotivoMaximo);
        b.Property(r => r.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(r => r.PacienteId);
        b.HasIndex(r => r.Prazo).HasFilter("\"Situacao\" = 1");
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>O prazo de retorno do cadastro (tipo de atendimento × convênio). Um ativo por par; o anterior fica desativado.</summary>
internal sealed class MapeamentoDoPrazoDeRetorno : IEntityTypeConfiguration<PrazoDeRetorno>
{
    public void Configure(EntityTypeBuilder<PrazoDeRetorno> b)
    {
        b.ToTable("PrazosDeRetorno");
        b.HasKey(p => p.Id);
        b.HasOne<TipoDeAtendimentoDaAgenda>().WithMany().HasForeignKey(p => p.TipoDeAtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(p => p.ConvenioId).OnDelete(DeleteBehavior.Restrict);
        b.Property(p => p.DefinidoPorNome).HasMaxLength(200).IsRequired();
        b.Property(p => p.DesativadoPorNome).HasMaxLength(200);
        b.HasIndex(p => new { p.TipoDeAtendimentoId, p.ConvenioId }).HasFilter("\"Ativo\"");
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>Os documentos para entregar. O protocolo é único; nada se apaga (cancelado guarda o motivo).</summary>
internal sealed class MapeamentoDoDocumentoParaEntregar : IEntityTypeConfiguration<DocumentoParaEntregar>
{
    public void Configure(EntityTypeBuilder<DocumentoParaEntregar> b)
    {
        b.ToTable("DocumentosParaEntregar");
        b.HasKey(d => d.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(d => d.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(d => d.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(d => d.Protocolo).HasMaxLength(16).IsRequired();
        b.HasIndex(d => d.Protocolo).IsUnique();
        b.Property(d => d.Tipo).HasConversion<int>();
        b.Property(d => d.Situacao).HasConversion<int>();
        b.Property(d => d.Descricao).HasMaxLength(DocumentoParaEntregar.DescricaoMaxima).IsRequired();
        b.Property(d => d.Observacao).HasMaxLength(DocumentoParaEntregar.ObservacaoMaxima);
        b.Property(d => d.PedidoPorNome).HasMaxLength(200).IsRequired();
        b.Property(d => d.NaClinicaPorNome).HasMaxLength(200);
        b.Property(d => d.AvisadoPorNome).HasMaxLength(200);
        b.Property(d => d.MeioDoAviso).HasConversion<int?>();
        b.Property(d => d.EntreguePorNome).HasMaxLength(200);
        b.Property(d => d.Forma).HasConversion<int?>();
        b.Property(d => d.QuemRetirou).HasConversion<int?>();
        b.Property(d => d.RetiradoPorNome).HasMaxLength(DocumentoParaEntregar.NomeMaximo);
        b.Property(d => d.DocumentoDeQuemRetirou).HasMaxLength(30);
        b.Property(d => d.EnviadoPara).HasMaxLength(DocumentoParaEntregar.EnviadoParaMaximo);
        b.Property(d => d.CanceladoPorNome).HasMaxLength(200);
        b.Property(d => d.MotivoDoCancelamento).HasMaxLength(DocumentoParaEntregar.ObservacaoMaxima);
        b.HasIndex(d => d.PacienteId);
        b.HasIndex(d => d.Situacao).HasFilter("\"Situacao\" < 5");
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}
