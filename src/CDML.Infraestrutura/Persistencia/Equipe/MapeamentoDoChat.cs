using CDML.Dominio.Equipe;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Equipe;

// O chat da equipe (dono, 21/11/2026): conversas, quem está nelas (e até quando leu) e as mensagens. Só acrescenta tabelas;
// a migração é gerada por quem integra. Os recados internos antigos ficam onde estão e aparecem no chat como conversa só de leitura.

internal sealed class MapeamentoDaConversa : IEntityTypeConfiguration<Conversa>
{
    public void Configure(EntityTypeBuilder<Conversa> e)
    {
        e.ToTable("equipe_conversas");
        e.HasKey(c => c.Id);
        e.Property(c => c.Tipo).HasConversion<int>();
        e.Property(c => c.Nome).HasMaxLength(Conversa.NomeMaximo);
        e.Property(c => c.CriadaPorNome).HasMaxLength(120).IsRequired();
        e.HasIndex(c => c.UltimaEm);
    }
}

internal sealed class MapeamentoDoMembroDaConversa : IEntityTypeConfiguration<MembroDaConversa>
{
    public void Configure(EntityTypeBuilder<MembroDaConversa> e)
    {
        e.ToTable("equipe_conversas_membros");
        e.HasKey(m => m.Id);
        e.Property(m => m.Nome).HasMaxLength(120).IsRequired();
        e.HasIndex(m => new { m.ConversaId, m.UsuarioId }).IsUnique();
        e.HasIndex(m => m.UsuarioId);
        e.HasOne<Conversa>().WithMany().HasForeignKey(m => m.ConversaId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MapeamentoDaMensagemDoChat : IEntityTypeConfiguration<MensagemDoChat>
{
    public void Configure(EntityTypeBuilder<MensagemDoChat> e)
    {
        e.ToTable("equipe_mensagens");
        e.HasKey(m => m.Id);
        e.Property(m => m.AutorNome).HasMaxLength(120).IsRequired();
        e.Property(m => m.Texto).HasMaxLength(MensagemDoChat.TextoMaximo).IsRequired();
        e.HasIndex(m => new { m.ConversaId, m.EnviadaEm });
        e.HasOne<Conversa>().WithMany().HasForeignKey(m => m.ConversaId).OnDelete(DeleteBehavior.Restrict);
    }
}
