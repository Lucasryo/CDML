using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

/// <summary>
/// As mensagens de WhatsApp que o sistema mandou. A chave de idempotência é única (o mesmo horário não gera duas mensagens,
/// nem com duas máquinas); o id da Meta é único quando existe (é por ele que chegam status e respostas). Nada se apaga.
/// </summary>
internal sealed class MapeamentoDaMensagemDeWhatsApp : IEntityTypeConfiguration<MensagemDeWhatsApp>
{
    public void Configure(EntityTypeBuilder<MensagemDeWhatsApp> b)
    {
        b.ToTable("MensagensDeWhatsApp");
        b.HasKey(m => m.Id);
        b.Property(m => m.Id).ValueGeneratedNever();
        b.Property(m => m.Finalidade).HasConversion<int>();
        b.Property(m => m.Situacao).HasConversion<int>();
        b.Property(m => m.Resposta).HasConversion<int>();
        b.Property(m => m.ChaveDeIdempotencia).HasMaxLength(MensagemDeWhatsApp.ChaveMaxima).IsRequired();
        b.Property(m => m.Modelo).HasMaxLength(512).IsRequired();
        b.Property(m => m.TelefoneMascarado).HasMaxLength(30).IsRequired();
        b.Property(m => m.IdNaMeta).HasMaxLength(200);
        b.Property(m => m.Motivo).HasMaxLength(MensagemDeWhatsApp.MotivoMaximo);
        b.Property(m => m.CriadaPorNome).HasMaxLength(200).IsRequired();
        b.HasOne<Agendamento>().WithMany().HasForeignKey(m => m.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(m => m.PacienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProfissionalDaClinica>().WithMany().HasForeignKey(m => m.ProfissionalId).OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(m => m.ChaveDeIdempotencia).IsUnique();
        b.HasIndex(m => m.IdNaMeta).IsUnique().HasFilter("\"IdNaMeta\" IS NOT NULL");
        b.HasIndex(m => m.AgendamentoId);
        // A tarefa procura as que ficaram "preparadas" (envio interrompido).
        b.HasIndex(m => m.Situacao).HasFilter("\"Situacao\" = 1");
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>O que os pacientes mandaram. O id da Meta é único: a reentrega do webhook não faz nada duas vezes.</summary>
internal sealed class MapeamentoDaMensagemRecebidaDoWhatsApp : IEntityTypeConfiguration<MensagemRecebidaDoWhatsApp>
{
    public void Configure(EntityTypeBuilder<MensagemRecebidaDoWhatsApp> b)
    {
        b.ToTable("MensagensRecebidasDoWhatsApp");
        b.HasKey(m => m.Id);
        b.Property(m => m.Id).ValueGeneratedNever();
        b.Property(m => m.Tipo).HasConversion<int>();
        b.Property(m => m.Interpretacao).HasConversion<int>();
        b.Property(m => m.Desfecho).HasConversion<int>();
        b.Property(m => m.IdNaMeta).HasMaxLength(200).IsRequired();
        b.Property(m => m.Telefone).HasMaxLength(20).IsRequired();
        b.Property(m => m.Texto).HasMaxLength(MensagemRecebidaDoWhatsApp.TextoMaximo);
        b.Property(m => m.Efeito).HasMaxLength(300).IsRequired();
        b.Property(m => m.ResolvidaPorNome).HasMaxLength(200);
        b.Ignore(m => m.Pendente);
        b.HasOne<MensagemDeWhatsApp>().WithMany().HasForeignKey(m => m.MensagemId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Agendamento>().WithMany().HasForeignKey(m => m.AgendamentoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Contraparte>().WithMany().HasForeignKey(m => m.PacienteId).OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(m => m.IdNaMeta).IsUnique();
        // O sino e a tela contam as que pedem ação e não foram resolvidas.
        b.HasIndex(m => m.RecebidaEm).HasFilter("\"PedeAcao\" AND \"ResolvidaEm\" IS NULL").HasDatabaseName("IX_MensagensRecebidasDoWhatsApp_Pendentes");
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}

/// <summary>A decisão da clínica sobre o WhatsApp (uma linha). As credenciais nunca vêm para cá: são variáveis de ambiente.</summary>
internal sealed class MapeamentoDaConfiguracaoDoWhatsApp : IEntityTypeConfiguration<ConfiguracaoDoWhatsApp>
{
    public void Configure(EntityTypeBuilder<ConfiguracaoDoWhatsApp> b)
    {
        b.ToTable("ConfiguracaoDoWhatsApp");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).ValueGeneratedNever();
        b.Property(c => c.AlteradaPorNome).HasMaxLength(200).IsRequired();
        Convencoes.Versionar(b);
        Convencoes.AplicarPadroes(b);
    }
}
