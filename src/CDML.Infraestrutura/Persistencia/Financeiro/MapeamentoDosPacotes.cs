using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

internal sealed class MapeamentoDoPacoteDoCatalogo : IEntityTypeConfiguration<PacoteDoCatalogo>
{
    public void Configure(EntityTypeBuilder<PacoteDoCatalogo> b)
    {
        b.ToTable("PacotesDoCatalogo");
        b.HasKey(p => p.Id);
        b.Property(p => p.Nome).HasMaxLength(PacoteDoCatalogo.NomeMaximo).IsRequired();
        b.Property(p => p.CodigoDoProcedimento).HasMaxLength(10);
        b.Property(p => p.Tipo).HasConversion<int>();
        b.Property(p => p.CriadoPorNome).HasMaxLength(200).IsRequired();
        b.Property(p => p.EncerradoPorNome).HasMaxLength(200);
        b.Ignore(p => p.Ativo);
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoPacoteDoPaciente : IEntityTypeConfiguration<PacoteDoPaciente>
{
    public void Configure(EntityTypeBuilder<PacoteDoPaciente> b)
    {
        b.ToTable("PacotesDosPacientes");
        b.HasKey(p => p.Id);
        b.Property(p => p.Nome).HasMaxLength(PacoteDoCatalogo.NomeMaximo).IsRequired();
        b.Property(p => p.CodigoDoProcedimento).HasMaxLength(10);
        b.Property(p => p.Tipo).HasConversion<int>();
        b.Property(p => p.VendidoPorNome).HasMaxLength(200).IsRequired();
        b.Property(p => p.CanceladoPorNome).HasMaxLength(200);
        b.Property(p => p.MotivoDoCancelamento).HasMaxLength(PacoteDoPaciente.MotivoMaximo);
        b.Property(p => p.CancelamentoPedidoPorNome).HasMaxLength(200);
        b.Property(p => p.MotivoDoPedidoDeCancelamento).HasMaxLength(PacoteDoPaciente.MotivoMaximo);
        b.Property(p => p.MotivoDoAjusteDaDevolucao).HasMaxLength(PacoteDoPaciente.MotivoMaximo);
        b.Ignore(p => p.CancelamentoPedido);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(p => p.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PacoteDoCatalogo>().WithMany().HasForeignKey(p => p.CatalogoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Titulo>().WithMany().HasForeignKey(p => p.TituloId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<OrcamentoDoParticular>().WithMany().HasForeignKey(p => p.OrcamentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(p => new { p.PacienteId, p.ValidoAte });
        Convencoes.AplicarPadroes(b);
    }
}

internal sealed class MapeamentoDoConsumoDePacote : IEntityTypeConfiguration<ConsumoDePacote>
{
    /// <summary>Um atendimento consome no máximo uma sessão viva: a segunda chamada (duplo clique, duas portas) é recusada no banco.</summary>
    public const string IndiceUmPorAtendimento = "IX_ConsumosDePacote_UmVivoPorAtendimento";

    public void Configure(EntityTypeBuilder<ConsumoDePacote> b)
    {
        b.ToTable("ConsumosDePacote");
        b.HasKey(c => c.Id);
        b.Property(c => c.ConsumidoPorNome).HasMaxLength(200).IsRequired();
        b.Property(c => c.DevolvidoPorNome).HasMaxLength(200);
        b.Property(c => c.MotivoDaDevolucao).HasMaxLength(PacoteDoPaciente.MotivoMaximo);
        b.Ignore(c => c.Vivo);
        b.HasOne<PacoteDoPaciente>().WithMany().HasForeignKey(c => c.PacoteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(c => c.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(c => c.PacoteId);
        b.HasIndex(c => c.AgendamentoId).IsUnique().HasFilter("\"DevolvidoEm\" IS NULL").HasDatabaseName(IndiceUmPorAtendimento);
        Convencoes.AplicarPadroes(b);
    }
}
