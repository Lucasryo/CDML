using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

/// <summary>As regras de retenção (cadastro da clínica). Nada se apaga: sai de uso desativada.</summary>
internal sealed class MapeamentoDaRegraDeRetencao : IEntityTypeConfiguration<RegraDeRetencao>
{
    public void Configure(EntityTypeBuilder<RegraDeRetencao> b)
    {
        b.ToTable("RegrasDeRetencao");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).ValueGeneratedNever();
        b.Property(r => r.Nome).HasMaxLength(RegraDeRetencao.NomeMaximo).IsRequired();
        b.Property(r => r.Tipo).HasConversion<int>();
        b.Property(r => r.Pagamento).HasConversion<int>();
        b.Property(r => r.Modelo).HasConversion<int>();
        b.Property(r => r.Especialidade).HasMaxLength(TipoDeAtendimentoDaAgenda.EspecialidadeMaxima);
        b.Property(r => r.CriadaPorNome).HasMaxLength(200).IsRequired();
        b.Property(r => r.AlteradaPorNome).HasMaxLength(200);
        b.Property(r => r.DesativadaPorNome).HasMaxLength(200);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(r => r.ProfissionalId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TipoDeAtendimentoDaAgenda>().WithMany().HasForeignKey(r => r.TipoDeAtendimentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(r => r.ConvenioId).OnDelete(DeleteBehavior.Restrict);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>Os convites de retenção (pelo WhatsApp do sistema ou contato registrado). Nada se apaga.</summary>
internal sealed class MapeamentoDoConviteDeRetencao : IEntityTypeConfiguration<ConviteDeRetencao>
{
    public void Configure(EntityTypeBuilder<ConviteDeRetencao> b)
    {
        b.ToTable("ConvitesDeRetencao");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).ValueGeneratedNever();
        b.Property(c => c.Meio).HasConversion<int>();
        b.Property(c => c.Resposta).HasConversion<int>();
        b.Property(c => c.PorNome).HasMaxLength(200).IsRequired();
        b.Property(c => c.Resumo).HasMaxLength(ConviteDeRetencao.ResumoMaximo);
        b.HasOne<RegraDeRetencao>().WithMany().HasForeignKey(c => c.RegraId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(c => c.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MensagemDeWhatsApp>().WithMany().HasForeignKey(c => c.MensagemId).OnDelete(DeleteBehavior.Restrict);
        // A resposta do webhook acha o convite pela mensagem (uma mensagem, um convite).
        b.HasIndex(c => c.MensagemId).IsUnique().HasFilter("\"MensagemId\" IS NOT NULL");
        b.HasIndex(c => new { c.RegraId, c.PacienteId, c.Em });
        b.HasIndex(c => c.Em);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>As dispensas de um paciente numa regra. Uma nova vale sobre a anterior; nada se apaga.</summary>
internal sealed class MapeamentoDaDispensaDaRetencao : IEntityTypeConfiguration<DispensaDaRetencao>
{
    public void Configure(EntityTypeBuilder<DispensaDaRetencao> b)
    {
        b.ToTable("DispensasDaRetencao");
        b.HasKey(d => d.Id);
        b.Property(d => d.Id).ValueGeneratedNever();
        b.Property(d => d.Motivo).HasMaxLength(DispensaDaRetencao.MotivoMaximo).IsRequired();
        b.Property(d => d.PorNome).HasMaxLength(200).IsRequired();
        b.HasOne<RegraDeRetencao>().WithMany().HasForeignKey(d => d.RegraId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(d => d.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(d => new { d.PacienteId, d.RegraId });
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>O aceite do convite e o "não receber mais", um por paciente (o Id é o do paciente).</summary>
internal sealed class MapeamentoDaPreferenciaDeRetencao : IEntityTypeConfiguration<PreferenciaDeRetencao>
{
    public void Configure(EntityTypeBuilder<PreferenciaDeRetencao> b)
    {
        b.ToTable("PreferenciasDeRetencao");
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.OrigemDoAceite).HasMaxLength(PreferenciaDeRetencao.TextoMaximo);
        b.Property(p => p.AceitePorNome).HasMaxLength(200);
        b.Property(p => p.MotivoDeNaoReceber).HasConversion<int?>();
        b.Property(p => p.ObservacaoDeNaoReceber).HasMaxLength(PreferenciaDeRetencao.TextoMaximo);
        b.Property(p => p.NaoRecebePorNome).HasMaxLength(200);
        b.HasOne<Contraparte>().WithOne().HasForeignKey<PreferenciaDeRetencao>(p => p.Id).OnDelete(DeleteBehavior.Restrict);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>A decisão da clínica sobre os convites (uma linha).</summary>
internal sealed class MapeamentoDaConfiguracaoDaRetencao : IEntityTypeConfiguration<ConfiguracaoDaRetencao>
{
    public void Configure(EntityTypeBuilder<ConfiguracaoDaRetencao> b)
    {
        b.ToTable("ConfiguracaoDaRetencao");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).ValueGeneratedNever();
        b.Property(c => c.PrecoPorMensagem).HasPrecision(10, 4);
        b.Property(c => c.AlteradaPorNome).HasMaxLength(200).IsRequired();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}
