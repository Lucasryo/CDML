using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

// Atendimento à prova de erro (Etapa12): as regras do convênio na agenda, a liberação da trava e a conclusão automática.

internal sealed class MapeamentoDasRegrasDoConvenioNaAgenda : IEntityTypeConfiguration<RegrasDoConvenioNaAgenda>
{
    public void Configure(EntityTypeBuilder<RegrasDoConvenioNaAgenda> b)
    {
        b.ToTable("RegrasDoConvenioNaAgenda");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).ValueGeneratedNever();
        b.HasOne<ConvenioDeFaturamento>().WithOne().HasForeignKey<RegrasDoConvenioNaAgenda>(r => r.Id).OnDelete(DeleteBehavior.Restrict);
        b.Property(r => r.TiposNaoCobertos).IsRequired();
        b.Property(r => r.AlteradoPorNome).HasMaxLength(200).IsRequired();
        b.Ignore(r => r.IntervaloEfetivo);
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaLiberacaoDaTravaDeConsulta : IEntityTypeConfiguration<LiberacaoDaTravaDeConsulta>
{
    public void Configure(EntityTypeBuilder<LiberacaoDaTravaDeConsulta> b)
    {
        b.ToTable("LiberacoesDaTravaDeConsulta");
        b.HasKey(l => l.Id);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(l => l.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ConvenioDeFaturamento>().WithMany().HasForeignKey(l => l.ConvenioId).OnDelete(DeleteBehavior.Restrict);
        b.Property(l => l.Motivo).HasMaxLength(LiberacaoDaTravaDeConsulta.MotivoMaximo).IsRequired();
        b.Property(l => l.LiberadaPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(l => new { l.PacienteId, l.ConvenioId, l.Data });
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDaConclusaoAutomatica : IEntityTypeConfiguration<ConclusaoAutomaticaDoProfissional>
{
    public void Configure(EntityTypeBuilder<ConclusaoAutomaticaDoProfissional> b)
    {
        b.ToTable("ConclusaoAutomaticaDosProfissionais");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).ValueGeneratedNever();
        b.HasOne<AgendaDoProfissional>().WithOne().HasForeignKey<ConclusaoAutomaticaDoProfissional>(c => c.Id).OnDelete(DeleteBehavior.Restrict);
        b.Property(c => c.AlteradaPorNome).HasMaxLength(200).IsRequired();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}
