using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

/// <summary>Os tipos de atendimento da agenda (cadastro da clínica). Desativar não apaga: os agendamentos antigos apontam para ele.</summary>
internal sealed class MapeamentoDoTipoDeAtendimentoDaAgenda : IEntityTypeConfiguration<TipoDeAtendimentoDaAgenda>
{
    public void Configure(EntityTypeBuilder<TipoDeAtendimentoDaAgenda> b)
    {
        b.ToTable("TiposDeAtendimentoDaAgenda");
        b.HasKey(t => t.Id);
        b.Property(t => t.Nome).HasMaxLength(TipoDeAtendimentoDaAgenda.NomeMaximo).IsRequired();
        b.Property(t => t.Natureza).HasConversion<int>();
        b.Property(t => t.Especialidade).HasMaxLength(TipoDeAtendimentoDaAgenda.EspecialidadeMaxima);
        b.Property(t => t.CodigoDoProcedimento).HasMaxLength(10);
        b.Property(t => t.InstrucoesDePreparo).HasMaxLength(TipoDeAtendimentoDaAgenda.PreparoMaximo);
        // Onde é feito (0 = na clínica, que é o que já estava gravado; 1 = em parceria) e os convênios parceiros (vazio no que já
        // estava gravado): colunas novas. Os convênios são uma lista de Ids do cadastro do faturamento, como os procedimentos
        // que exigem autorização no convênio.
        b.Property(t => t.Local).HasConversion<int>();
        b.Property(t => t.ConveniosParceiros).HasColumnType("uuid[]").IsRequired().HasDefaultValueSql("'{}'::uuid[]");
        // Mapa do corpo, fase 2 (20/11/2026): colunas novas, todas opcionais (o que já estava gravado fica fora do mapa).
        b.Property(t => t.RegiaoDoCorpo).HasMaxLength(40);
        b.Property(t => t.MedidaDaSerie).HasMaxLength(TipoDeAtendimentoDaAgenda.MedidaMaxima);
        b.Property(t => t.UnidadeDaSerie).HasMaxLength(TipoDeAtendimentoDaAgenda.UnidadeMaxima);
        b.Property(t => t.ReferenciaDaSerie).HasPrecision(12, 2);
        b.Property(t => t.ReferenciaEhMinima).HasDefaultValue(false);
        b.Ignore(t => t.EmParceria);
        b.Property(t => t.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(t => t.AlteradoPorNome).HasMaxLength(200);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>As tentativas de contato de cada agendamento. Só se acrescenta.</summary>
internal sealed class MapeamentoDoContatoDoAgendamento : IEntityTypeConfiguration<ContatoDoAgendamento>
{
    public void Configure(EntityTypeBuilder<ContatoDoAgendamento> b)
    {
        b.ToTable("ContatosDosAgendamentos");
        b.HasKey(c => c.Id);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(c => c.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(c => c.Meio).HasConversion<int>();
        b.Property(c => c.Resultado).HasConversion<int>();
        b.Property(c => c.Observacao).HasMaxLength(ContatoDoAgendamento.ObservacaoMaxima);
        b.Property(c => c.RegistradoPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(c => c.AgendamentoId);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>A série de agendamentos: o pedido e quantos couberam (cada sessão é um agendamento com o Id da série).</summary>
internal sealed class MapeamentoDaSerieDeAgendamentos : IEntityTypeConfiguration<SerieDeAgendamentos>
{
    public void Configure(EntityTypeBuilder<SerieDeAgendamentos> b)
    {
        b.ToTable("SeriesDeAgendamentos");
        b.HasKey(s => s.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(s => s.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(s => s.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TipoDeAtendimentoDaAgenda>().WithMany().HasForeignKey(s => s.TipoDeAtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(s => s.CriadaPorNome).HasMaxLength(200).IsRequired();
        b.Property(s => s.CanceladaPorNome).HasMaxLength(200);
        b.Property(s => s.MotivoDoCancelamento).HasMaxLength(300);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>A lista de espera. Nada se apaga: sai agendado (com o horário) ou retirado (com o motivo).</summary>
internal sealed class MapeamentoDoPedidoDeEspera : IEntityTypeConfiguration<PedidoDeEspera>
{
    public void Configure(EntityTypeBuilder<PedidoDeEspera> b)
    {
        b.ToTable("ListaDeEspera");
        b.HasKey(e => e.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(e => e.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(e => e.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TipoDeAtendimentoDaAgenda>().WithMany().HasForeignKey(e => e.TipoDeAtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(e => e.ConvenioId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(e => e.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(e => e.Especialidade).HasMaxLength(TipoDeAtendimentoDaAgenda.EspecialidadeMaxima);
        b.Property(e => e.Periodos).HasConversion<int>();
        b.Property(e => e.Prioridade).HasConversion<int>();
        b.Property(e => e.Situacao).HasConversion<int>();
        b.Property(e => e.Observacao).HasMaxLength(PedidoDeEspera.ObservacaoMaxima);
        b.Property(e => e.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(e => e.SaiuPorNome).HasMaxLength(200);
        b.Property(e => e.MotivoDaSaida).HasMaxLength(200);
        b.Ignore(e => e.Aguardando);

        // A grade, a procura e o aviso do sino leem só quem está aguardando.
        b.HasIndex(e => e.Situacao).HasFilter("\"Situacao\" = 1");
        b.HasIndex(e => e.PacienteId);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>As vagas oferecidas a quem estava na lista, e no que deu. Só se acrescenta.</summary>
internal sealed class MapeamentoDaOfertaDeVaga : IEntityTypeConfiguration<OfertaDeVaga>
{
    public void Configure(EntityTypeBuilder<OfertaDeVaga> b)
    {
        b.ToTable("OfertasDeVaga");
        b.HasKey(o => o.Id);
        b.HasOne<PedidoDeEspera>().WithMany().HasForeignKey(o => o.EsperaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(o => o.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(o => o.Resultado).HasConversion<int>();
        b.Property(o => o.Observacao).HasMaxLength(OfertaDeVaga.ObservacaoMaxima);
        b.Property(o => o.PorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(o => o.EsperaId);
        Convencoes.AplicarPadroes(b);
    }
}
