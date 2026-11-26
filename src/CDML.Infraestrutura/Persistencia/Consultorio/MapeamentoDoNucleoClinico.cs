using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Consultorio;

internal sealed class MapeamentoDoProblemaDoPaciente : IEntityTypeConfiguration<ProblemaDoPaciente>
{
    public void Configure(EntityTypeBuilder<ProblemaDoPaciente> b)
    {
        b.ToTable("ProblemasDosPacientes");
        b.HasKey(p => p.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(p => p.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.Property(p => p.Tipo).HasConversion<int>();
        b.Property(p => p.Gravidade).HasConversion<int?>();
        b.Property(p => p.Situacao).HasConversion<int>();
        b.Property(p => p.Descricao).HasMaxLength(ProblemaDoPaciente.DescricaoMaxima).IsRequired();
        b.Property(p => p.RegistradoPorNome).HasMaxLength(200).IsRequired();
        b.Property(p => p.AlteradoPorNome).HasMaxLength(200);
        b.Property(p => p.MotivoDoEngano).HasMaxLength(ProblemaDoPaciente.MotivoMaximo);
        // Painel do paciente (fase 2, v48): CID, início e acompanhar do problema. A migração é gerada na rodada.
        b.Property(p => p.Cid).HasMaxLength(10);
        b.Property(p => p.Desde);
        b.Property(p => p.Acompanhar).IsRequired();
        b.Ignore(p => p.AlergiaAtiva);
        b.HasIndex(p => p.PacienteId);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>A central de documentos: número único por ano e código único (o índice segura a corrida de dois documentos).</summary>
internal sealed class MapeamentoDaCentralDeDocumentos : IEntityTypeConfiguration<DocumentoNaCentralDeDocumentos>
{
    public void Configure(EntityTypeBuilder<DocumentoNaCentralDeDocumentos> b)
    {
        b.ToTable("CentralDeDocumentos");
        b.HasKey(d => d.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(d => d.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(d => d.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(d => d.Tipo).HasConversion<int>();
        b.Property(d => d.Codigo).HasMaxLength(9).IsRequired();
        b.Property(d => d.Titulo).HasMaxLength(DocumentoNaCentralDeDocumentos.TituloMaximo).IsRequired();
        b.Property(d => d.Conteudo).IsRequired();
        b.Property(d => d.ProfissionalNome).HasMaxLength(200).IsRequired();
        b.Property(d => d.EmitidoPorNome).HasMaxLength(200).IsRequired();
        b.Property(d => d.CanceladoPorNome).HasMaxLength(200);
        b.Property(d => d.MotivoDoCancelamento).HasMaxLength(DocumentoNaCentralDeDocumentos.MotivoMaximo);
        b.Ignore(d => d.Numero);
        b.Ignore(d => d.Situacao);
        b.HasIndex(d => new { d.Ano, d.Sequencia }).IsUnique().HasDatabaseName("IX_CentralDeDocumentos_Numero");
        b.HasIndex(d => d.Codigo).IsUnique().HasDatabaseName("IX_CentralDeDocumentos_CodigoDeConferencia");
        b.HasIndex(d => new { d.Tipo, d.OrigemId }).IsUnique();
        b.HasIndex(d => d.PacienteId);
        // O sino do profissional: os emitidos em nome dele ainda não vistos.
        b.HasIndex(d => new { d.AssinanteId, d.EmitidoEmNome, d.VistoPeloAssinanteEm });
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaLeituraDoProntuario : IEntityTypeConfiguration<LeituraDoProntuario>
{
    public void Configure(EntityTypeBuilder<LeituraDoProntuario> b)
    {
        b.ToTable("LeiturasDoProntuario");
        b.HasKey(l => l.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(l => l.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.Property(l => l.Onde).HasConversion<int>();
        b.Property(l => l.UsuarioNome).HasMaxLength(200).IsRequired();
        b.Property(l => l.Detalhe).HasMaxLength(LeituraDoProntuario.DetalheMaximo);
        b.HasIndex(l => new { l.PacienteId, l.Em });
        b.HasIndex(l => new { l.UsuarioId, l.Em });
        // A auditoria (Gestão › Auditoria) lê as leituras de todos os pacientes por data.
        b.HasIndex(l => l.Em);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>A tabela da antiga triagem: a função saiu do sistema (22/11/2026) e o código não lê nem grava mais. O mapeamento fica para o EF não gerar migração que a apague.</summary>
internal sealed class MapeamentoDaTriagem : IEntityTypeConfiguration<TriagemDoAtendimento>
{
    public void Configure(EntityTypeBuilder<TriagemDoAtendimento> b)
    {
        b.ToTable("TriagensDosAtendimentos");
        b.HasKey(t => t.Id);
        b.HasOne<CDML.Dominio.Recepcao.Agendamento>().WithMany().HasForeignKey(t => t.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(t => t.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.Property(t => t.Queixa).HasMaxLength(TriagemDoAtendimento.QueixaMaxima).IsRequired();
        b.Property(t => t.Temperatura).HasPrecision(4, 1);
        b.Property(t => t.Peso).HasPrecision(5, 1);
        b.Property(t => t.Classificacao).HasConversion<int>();
        b.Property(t => t.Sugerida).HasConversion<int>();
        b.Property(t => t.JustificativaAbaixoDoSugerido).HasMaxLength(TriagemDoAtendimento.JustificativaMaxima);
        b.Property(t => t.Observacao).HasMaxLength(TriagemDoAtendimento.ObservacaoMaxima);
        b.Property(t => t.RegistradaPorNome).HasMaxLength(200).IsRequired();
        b.Property(t => t.RegistroNoConselho).HasMaxLength(60).IsRequired();
        b.HasIndex(t => t.AgendamentoId).IsUnique();
        b.HasIndex(t => t.PacienteId);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>A sala de procedimentos: um registro por procedimento (índice único: o duplo clique não registra dois).</summary>
internal sealed class MapeamentoDaExecucaoNaSala : IEntityTypeConfiguration<ExecucaoNaSala>
{
    public void Configure(EntityTypeBuilder<ExecucaoNaSala> b)
    {
        b.ToTable("ExecucoesNaSala");
        b.HasKey(e => e.Id);
        b.HasOne<ProcedimentoNoAtendimento>().WithMany().HasForeignKey(e => e.ProcedimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CDML.Dominio.Recepcao.Agendamento>().WithMany().HasForeignKey(e => e.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(e => e.Desfecho).HasConversion<int>();
        b.Property(e => e.Observacao).HasMaxLength(ExecucaoNaSala.ObservacaoMaxima);
        b.Property(e => e.RegistradaPorNome).HasMaxLength(200).IsRequired();
        b.Property(e => e.RegistroNoConselho).HasMaxLength(60).IsRequired();
        b.HasIndex(e => e.ProcedimentoId).IsUnique();
        b.HasIndex(e => e.AgendamentoId);
        Convencoes.AplicarPadroes(b);
    }
}
