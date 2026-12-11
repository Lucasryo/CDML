using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Consultorio;

/// <summary>
/// O atendimento no consultório: um por agendamento (índice único: dois cliques em "Chamar" não abrem dois). A versão (xmin)
/// segura duas abas gravando a mesma evolução, e a finalização em dobro.
/// </summary>
internal sealed class MapeamentoDoAtendimentoClinico : IEntityTypeConfiguration<AtendimentoClinico>
{
    public void Configure(EntityTypeBuilder<AtendimentoClinico> b)
    {
        b.ToTable("AtendimentosClinicos");
        b.HasKey(a => a.Id);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(a => a.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(a => a.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(a => a.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(a => a.Situacao).HasConversion<int>();
        b.Property(a => a.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(a => a.FinalizadoPorNome).HasMaxLength(200);
        b.Property(a => a.Queixa).HasMaxLength(AtendimentoClinico.QueixaMaxima);
        b.Property(a => a.Anamnese).HasMaxLength(AtendimentoClinico.AnamneseMaxima);
        b.Property(a => a.Evolucao).HasMaxLength(AtendimentoClinico.EvolucaoMaxima);
        b.Property(a => a.Cid).HasMaxLength(5);
        b.Property(a => a.ImportadoDe).HasMaxLength(AtendimentoClinico.SistemaDeOrigemMaximo);
        // v118 (A7, registro no paciente errado): colunas novas (aditivas, anuláveis), geradas na integração.
        b.Property(a => a.PacienteErradoPorNome).HasMaxLength(200);
        b.Property(a => a.MotivoDoPacienteErrado).HasMaxLength(AtendimentoClinico.MotivoDoPacienteErradoMaximo);
        b.Ignore(a => a.NoPacienteErrado);
        b.Property(a => a.Temperatura).HasPrecision(4, 1);
        b.Property(a => a.Peso).HasPrecision(5, 1);
        b.HasIndex(a => a.AgendamentoId).IsUnique();
        b.HasIndex(a => a.PacienteId);
        b.HasIndex(a => new { a.ProfissionalId, a.CriadoEm });
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>O achado por região do mapa do corpo (dono, 20/11/2026): um por região e atendimento.</summary>
internal sealed class MapeamentoDoResultadoDeExame : IEntityTypeConfiguration<ResultadoDeExame>
{
    public void Configure(EntityTypeBuilder<ResultadoDeExame> b)
    {
        b.ToTable("ResultadosDeExame");
        b.HasKey(r => r.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(r => r.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CDML.Dominio.Recepcao.TipoDeAtendimentoDaAgenda>().WithMany().HasForeignKey(r => r.TipoDeExameId).OnDelete(DeleteBehavior.Restrict);
        b.Property(r => r.Valor).HasPrecision(12, 2);
        b.Property(r => r.Resumo).HasMaxLength(ResultadoDeExame.ResumoMaximo).IsRequired();
        b.Property(r => r.LaudadoPor).HasMaxLength(ResultadoDeExame.LaudadoPorMaximo);
        b.Property(r => r.RegistradoPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(r => new { r.PacienteId, r.TipoDeExameId, r.RealizadoEm });
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoAdendoAoExamePorRegiao : IEntityTypeConfiguration<AdendoAoExamePorRegiao>
{
    public void Configure(EntityTypeBuilder<AdendoAoExamePorRegiao> b)
    {
        b.ToTable("AdendosAoExamePorRegiao");
        b.HasKey(a => a.Id);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(a => a.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(a => a.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.Property(a => a.Regiao).HasMaxLength(40).IsRequired();
        b.Property(a => a.Achado).HasMaxLength(AchadoPorRegiao.AchadoMaximo).IsRequired();
        b.Property(a => a.Conduta).HasMaxLength(AchadoPorRegiao.CondutaMaxima);
        b.Property(a => a.RegistradoPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(a => new { a.AtendimentoId, a.Regiao, a.RegistradoEm });
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoAchadoPorRegiao : IEntityTypeConfiguration<AchadoPorRegiao>
{
    public void Configure(EntityTypeBuilder<AchadoPorRegiao> b)
    {
        b.ToTable("AchadosPorRegiao");
        b.HasKey(a => a.Id);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(a => a.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(a => a.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.Property(a => a.Regiao).HasMaxLength(40).IsRequired();
        b.Property(a => a.Achado).HasMaxLength(AchadoPorRegiao.AchadoMaximo).IsRequired();
        b.Property(a => a.Conduta).HasMaxLength(AchadoPorRegiao.CondutaMaxima);
        b.Property(a => a.RegistradoPorNome).HasMaxLength(200).IsRequired();
        b.Property(a => a.AlteradoPorNome).HasMaxLength(200);
        b.HasIndex(a => new { a.AtendimentoId, a.Regiao }).IsUnique();
        b.HasIndex(a => a.PacienteId);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoAdendoDaEvolucao : IEntityTypeConfiguration<AdendoDaEvolucao>
{
    public void Configure(EntityTypeBuilder<AdendoDaEvolucao> b)
    {
        b.ToTable("AdendosDasEvolucoes");
        b.HasKey(a => a.Id);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(a => a.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(a => a.Texto).HasMaxLength(AdendoDaEvolucao.TextoMaximo).IsRequired();
        b.Property(a => a.AutorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(a => a.AtendimentoId);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>v118 (A7): o registro lançado no paciente errado, lacrado. Tabela nova (aditiva), gerada na integração.</summary>
internal sealed class MapeamentoDoRegistroRetiradoDoProntuario : IEntityTypeConfiguration<RegistroRetiradoDoProntuario>
{
    public void Configure(EntityTypeBuilder<RegistroRetiradoDoProntuario> b)
    {
        b.ToTable("RegistrosRetiradosDoProntuario");
        b.HasKey(r => r.Id);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(r => r.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(r => r.Conteudo).IsRequired();
        b.Property(r => r.Motivo).HasMaxLength(AtendimentoClinico.MotivoDoPacienteErradoMaximo).IsRequired();
        b.Property(r => r.PorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(r => r.AtendimentoId);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaPrescricao : IEntityTypeConfiguration<Prescricao>
{
    public void Configure(EntityTypeBuilder<Prescricao> b)
    {
        b.ToTable("Prescricoes");
        b.HasKey(p => p.Id);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(p => p.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(p => p.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.Property(p => p.Itens).IsRequired();
        b.Property(p => p.Orientacoes).HasMaxLength(Prescricao.OrientacoesMaximas);
        b.Property(p => p.ProfissionalNome).HasMaxLength(200).IsRequired();
        b.HasIndex(p => p.AtendimentoId);
        b.HasIndex(p => p.PacienteId);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoModeloDePrescricao : IEntityTypeConfiguration<ModeloDePrescricao>
{
    public void Configure(EntityTypeBuilder<ModeloDePrescricao> b)
    {
        b.ToTable("ModelosDePrescricao");
        b.HasKey(m => m.Id);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(m => m.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(m => m.Nome).HasMaxLength(ModeloDePrescricao.NomeMaximo).IsRequired();
        b.Property(m => m.Itens).IsRequired();
        b.Property(m => m.Orientacoes).HasMaxLength(Prescricao.OrientacoesMaximas);
        b.HasIndex(m => m.ProfissionalId);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoAtestado : IEntityTypeConfiguration<Atestado>
{
    public void Configure(EntityTypeBuilder<Atestado> b)
    {
        b.ToTable("Atestados");
        b.HasKey(a => a.Id);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(a => a.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(a => a.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.Property(a => a.Codigo).HasMaxLength(20).IsRequired();
        b.Property(a => a.Cid).HasMaxLength(5);
        b.Property(a => a.Observacao).HasMaxLength(Atestado.ObservacaoMaxima);
        b.Property(a => a.ProfissionalNome).HasMaxLength(200).IsRequired();
        b.HasIndex(a => a.Codigo).IsUnique();
        b.HasIndex(a => a.PacienteId);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>O pedido de exame do profissional. A ligação ao antigo pedido em parceria (coluna e índice) fica só para o banco: o código não a grava mais.</summary>
internal sealed class MapeamentoDoPedidoDeExame : IEntityTypeConfiguration<PedidoDeExame>
{
    public void Configure(EntityTypeBuilder<PedidoDeExame> b)
    {
        b.ToTable("PedidosDeExame");
        b.HasKey(p => p.Id);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(p => p.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(p => p.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TipoDeAtendimentoDaAgenda>().WithMany().HasForeignKey(p => p.TipoDeAtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PedidoDeExameEmParceria>().WithMany().HasForeignKey(p => p.PedidoEmParceriaId).OnDelete(DeleteBehavior.Restrict);
        b.Property(p => p.Exame).HasMaxLength(PedidoDeExame.ExameMaximo).IsRequired();
        b.Property(p => p.Indicacao).HasMaxLength(PedidoDeExame.IndicacaoMaxima);
        b.Property(p => p.ProfissionalNome).HasMaxLength(200).IsRequired();
        b.HasIndex(p => p.PacienteId);
        b.HasIndex(p => p.PedidoEmParceriaId).IsUnique();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoAnexoDoPaciente : IEntityTypeConfiguration<AnexoDoPaciente>
{
    public void Configure(EntityTypeBuilder<AnexoDoPaciente> b)
    {
        b.ToTable("AnexosDosPacientes");
        b.HasKey(a => a.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(a => a.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AtendimentoClinico>().WithMany().HasForeignKey(a => a.AtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(a => a.Tipo).HasConversion<int>();
        b.Property(a => a.Descricao).HasMaxLength(AnexoDoPaciente.DescricaoMaxima).IsRequired();
        b.Property(a => a.Chave).HasMaxLength(200).IsRequired();
        b.Property(a => a.NomeOriginal).HasMaxLength(200).IsRequired();
        b.Property(a => a.TipoDeConteudo).HasMaxLength(100).IsRequired();
        b.Property(a => a.Sha256).HasMaxLength(64).IsRequired();
        b.Property(a => a.EnviadoPorNome).HasMaxLength(200).IsRequired();
        // v100: o horário em que o paciente trouxe o exame e a saída com motivo (colunas novas, só acrescentam).
        b.HasOne<Agendamento>().WithMany().HasForeignKey(a => a.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(a => a.ApagadoPorNome).HasMaxLength(200);
        b.Property(a => a.MotivoDaExclusao).HasMaxLength(AnexoDoPaciente.DescricaoMaxima);
        b.Ignore(a => a.Apagado);
        b.HasIndex(a => a.PacienteId);
        b.HasIndex(a => a.AgendamentoId);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>Um resumo clínico por paciente: o id é o do paciente.</summary>
internal sealed class MapeamentoDoResumoClinico : IEntityTypeConfiguration<ResumoClinicoDoPaciente>
{
    public void Configure(EntityTypeBuilder<ResumoClinicoDoPaciente> b)
    {
        b.ToTable("ResumosClinicos");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).ValueGeneratedNever();
        b.HasOne<Contraparte>().WithMany().HasForeignKey(r => r.Id).OnDelete(DeleteBehavior.Restrict);
        b.Property(r => r.Alergias).HasMaxLength(ResumoClinicoDoPaciente.TextoMaximo);
        b.Property(r => r.MedicamentosEmUso).HasMaxLength(ResumoClinicoDoPaciente.TextoMaximo);
        b.Property(r => r.AtualizadoPorNome).HasMaxLength(200).IsRequired();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}
