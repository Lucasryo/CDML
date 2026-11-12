using Microsoft.EntityFrameworkCore;

namespace CDML.Infraestrutura.Persistencia;

/// <summary>
/// O banco da clínica. Cada módulo mapeia as suas entidades em classes
/// <see cref="IEntityTypeConfiguration{TEntity}"/> dentro de Persistencia/&lt;Modulo&gt;/, achadas aqui
/// sozinhas: ninguém precisa editar este arquivo para acrescentar tabela, e as frentes em paralelo
/// não brigam nele. Migração: só quem integra gera (uma por integração), nunca cada frente.
/// </summary>
public sealed class BancoCdml(DbContextOptions<BancoCdml> opcoes) : DbContext(opcoes)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema("cdml");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BancoCdml).Assembly);
    }
}
