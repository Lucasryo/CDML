using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

// A mesa da secretária (docs/decisoes/recepcao-mesa-da-secretaria.md). Migração: quem integra gera uma só.

/// <summary>Os movimentos do profissional no dia (chegou, pausa, voltou, foi embora). Só se acrescenta.</summary>
internal sealed class MapeamentoDaPresencaDoProfissional : IEntityTypeConfiguration<PresencaDoProfissional>
{
    public void Configure(EntityTypeBuilder<PresencaDoProfissional> b)
    {
        b.ToTable("PresencasDosProfissionais");
        b.HasKey(p => p.Id);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(p => p.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.Property(p => p.Movimento).HasConversion<int>();
        b.Property(p => p.Observacao).HasMaxLength(PresencaDoProfissional.ObservacaoMaxima);
        b.Property(p => p.RegistradoPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(p => new { p.Data, p.ProfissionalId });
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>O imprevisto do profissional e os pacientes afetados (congelados no registro). Nada se apaga: encerrado fica.</summary>
internal sealed class MapeamentoDoImprevistoDoProfissional : IEntityTypeConfiguration<ImprevistoDoProfissional>
{
    public void Configure(EntityTypeBuilder<ImprevistoDoProfissional> b)
    {
        b.ToTable("ImprevistosDosProfissionais");
        b.HasKey(i => i.Id);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(i => i.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<BloqueioDaAgenda>().WithMany().HasForeignKey(i => i.BloqueioId).OnDelete(DeleteBehavior.Restrict);
        b.Property(i => i.Tipo).HasConversion<int>();
        b.Property(i => i.Situacao).HasConversion<int>();
        b.Property(i => i.Motivo).HasMaxLength(ImprevistoDoProfissional.MotivoMaximo);
        b.Property(i => i.MotivoDoEncerramento).HasMaxLength(ImprevistoDoProfissional.MotivoMaximo);
        b.Property(i => i.RegistradoPorNome).HasMaxLength(200).IsRequired();
        b.Property(i => i.EncerradoPorNome).HasMaxLength(200);
        b.Ignore(i => i.Pendentes);
        b.HasIndex(i => new { i.Data, i.ProfissionalId });
        b.OwnsMany(i => i.Afetados, a =>
        {
            a.ToTable("PacientesAfetadosPorImprevisto");
            a.WithOwner().HasForeignKey(x => x.ImprevistoId);
            a.HasKey(x => x.Id);
            a.Property(x => x.Id).ValueGeneratedNever();
            a.HasOne<Agendamento>().WithMany().HasForeignKey(x => x.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
            a.HasOne<Contraparte>().WithMany().HasForeignKey(x => x.PacienteId).OnDelete(DeleteBehavior.Restrict);
            a.Property(x => x.MeioDoAviso).HasConversion<int?>();
            a.Property(x => x.Decisao).HasConversion<int?>();
            a.Property(x => x.DetalheDaDecisao).HasMaxLength(PacienteAfetado.DetalheMaximo);
            a.Property(x => x.AvisadoPorNome).HasMaxLength(200);
            a.Property(x => x.DecididoPorNome).HasMaxLength(200);
            a.Ignore(x => x.Pendente);
            a.HasIndex(x => x.AgendamentoId);
        });
        b.Navigation(i => i.Afetados).HasField("_afetados").UsePropertyAccessMode(PropertyAccessMode.Field);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>A passagem de turno da recepção. Imutável: corrige-se com outra, que aponta a anterior.</summary>
internal sealed class MapeamentoDaPassagemDeTurno : IEntityTypeConfiguration<PassagemDeTurno>
{
    public void Configure(EntityTypeBuilder<PassagemDeTurno> b)
    {
        b.ToTable("PassagensDeTurno");
        b.HasKey(p => p.Id);
        b.HasOne<PassagemDeTurno>().WithMany().HasForeignKey(p => p.SubstituiId).OnDelete(DeleteBehavior.Restrict);
        b.Property(p => p.RegistradaPorNome).HasMaxLength(200).IsRequired();
        b.Property(p => p.RecebimentosPorForma).HasMaxLength(200);
        b.Property(p => p.Pendencias).HasMaxLength(PassagemDeTurno.PendenciasMaximo);
        b.Property(p => p.Observacao).HasMaxLength(PassagemDeTurno.ObservacaoMaxima);
        b.HasIndex(p => new { p.Data, p.RegistradaEm });
        Convencoes.AplicarPadroes(b);
    }
}
