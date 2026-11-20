using CDML.Dominio.Recursos;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CDML.Infraestrutura.Persistencia.Recursos;

/// <summary>
/// O estado de cada recurso por escopo: uma linha por recurso, escopo e alvo (o índice único segura duas pessoas ao mesmo
/// tempo), com versão (xmin) para a alteração concorrente. Sem linha, o escopo herda.
/// </summary>
internal sealed class MapeamentoDaRegraDeRecurso : IEntityTypeConfiguration<RegraDeRecurso>
{
    public void Configure(EntityTypeBuilder<RegraDeRecurso> b)
    {
        b.ToTable("RegrasDeRecurso");
        b.HasKey(r => r.Id);
        b.Property(r => r.Chave).HasMaxLength(RegraDeRecurso.ChaveMaxima).IsRequired();
        b.Property(r => r.Escopo).HasConversion<int>();
        b.Property(r => r.Alvo).HasMaxLength(RegraDeRecurso.AlvoMaximo).IsRequired();
        b.Property(r => r.AlteradaPorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(r => new { r.Chave, r.Escopo, r.Alvo }).IsUnique().HasDatabaseName("IX_RegrasDeRecurso_Chave_Escopo_Alvo");
        Convencoes.AplicarPadroes(b);
        Convencoes.Versionar(b);
    }
}

/// <summary>A trilha das mudanças de recurso: só acrescenta (o código nunca altera nem apaga uma linha).</summary>
internal sealed class MapeamentoDaMudancaDeRecurso : IEntityTypeConfiguration<MudancaDeRecurso>
{
    public void Configure(EntityTypeBuilder<MudancaDeRecurso> b)
    {
        b.ToTable("MudancasDeRecurso");
        b.HasKey(m => m.Id);
        b.Property(m => m.Chave).HasMaxLength(RegraDeRecurso.ChaveMaxima).IsRequired();
        b.Property(m => m.Escopo).HasConversion<int>();
        b.Property(m => m.Alvo).HasMaxLength(RegraDeRecurso.AlvoMaximo).IsRequired();
        b.Property(m => m.AlvoNome).HasMaxLength(200).IsRequired();
        b.Property(m => m.Motivo).HasMaxLength(MudancaDeRecurso.MotivoMaximo);
        b.Property(m => m.PorNome).HasMaxLength(200).IsRequired();
        b.HasIndex(m => new { m.Chave, m.Em });
        Convencoes.AplicarPadroes(b);
    }
}
