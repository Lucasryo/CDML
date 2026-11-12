using CDML.Dominio.Acesso;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Acesso;

// As tabelas do acesso. O BancoCdml acha estas classes sozinho; a migração é gerada por quem integra.

internal sealed class MapeamentoDeUsuario : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> e)
    {
        e.ToTable("acesso_usuarios");
        e.HasKey(u => u.Id);
        e.Property(u => u.Nome).HasMaxLength(120).IsRequired();
        e.Property(u => u.Email).HasMaxLength(200).IsRequired();
        e.HasIndex(u => u.Email).IsUnique();
        e.Property(u => u.HashDaSenha).HasMaxLength(200).IsRequired();
        e.Property(u => u.SegredoDoSegundoFator).HasMaxLength(1000);
        e.Property(u => u.PermissoesExtras).HasColumnType("text[]");
        e.Property(u => u.PermissoesRetiradas).HasColumnType("text[]");
        e.HasOne<Perfil>().WithMany().HasForeignKey(u => u.PerfilId).OnDelete(DeleteBehavior.Restrict);
        e.Ignore(u => u.SegundoFatorCadastrado);
        e.Ignore(u => u.SenhaEhProvisoria);
    }
}

internal sealed class MapeamentoDePerfil : IEntityTypeConfiguration<Perfil>
{
    public void Configure(EntityTypeBuilder<Perfil> e)
    {
        e.ToTable("acesso_perfis");
        e.HasKey(p => p.Id);
        e.Property(p => p.Nome).HasMaxLength(80).IsRequired();
        e.HasIndex(p => p.Nome).IsUnique();
        e.Property(p => p.Permissoes).HasColumnType("text[]");
    }
}

internal sealed class MapeamentoDeCodigoDeRecuperacao : IEntityTypeConfiguration<CodigoDeRecuperacao>
{
    public void Configure(EntityTypeBuilder<CodigoDeRecuperacao> e)
    {
        e.ToTable("acesso_codigos_de_recuperacao");
        e.HasKey(c => c.Id);
        e.Property(c => c.Hash).HasMaxLength(64).IsRequired();
        e.HasIndex(c => c.UsuarioId);
        e.HasOne<Usuario>().WithMany().HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MapeamentoDePedidoDeRedefinicao : IEntityTypeConfiguration<PedidoDeRedefinicao>
{
    public void Configure(EntityTypeBuilder<PedidoDeRedefinicao> e)
    {
        e.ToTable("acesso_pedidos_de_redefinicao");
        e.HasKey(p => p.Id);
        e.Property(p => p.HashDoToken).HasMaxLength(64).IsRequired();
        e.HasIndex(p => p.HashDoToken).IsUnique();
        e.HasIndex(p => p.UsuarioId);
        e.HasOne<Usuario>().WithMany().HasForeignKey(p => p.UsuarioId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MapeamentoDePermissaoConhecida : IEntityTypeConfiguration<PermissaoConhecida>
{
    public void Configure(EntityTypeBuilder<PermissaoConhecida> e)
    {
        e.ToTable("acesso_permissoes_conhecidas");
        e.HasKey(p => p.Codigo);
        e.Property(p => p.Codigo).HasMaxLength(120);
    }
}

internal sealed class MapeamentoDeEventoDeAcesso : IEntityTypeConfiguration<EventoDeAcesso>
{
    public void Configure(EntityTypeBuilder<EventoDeAcesso> e)
    {
        e.ToTable("acesso_trilha");
        e.HasKey(t => t.Id);
        e.Property(t => t.Id).UseIdentityAlwaysColumn();
        e.Property(t => t.Tipo).HasConversion<string>().HasMaxLength(60);
        e.Property(t => t.Email).HasMaxLength(200);
        e.Property(t => t.Detalhe).HasMaxLength(2000);
        e.Property(t => t.Origem).HasMaxLength(64);
        e.HasIndex(t => t.Quando);
        e.HasIndex(t => t.UsuarioId);
    }
}
