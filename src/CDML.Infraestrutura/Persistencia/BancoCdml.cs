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
    /// <summary>
    /// Convenção para todas as tabelas: data com hora (DateTimeOffset) é gravada em UTC. O PostgreSQL
    /// guarda 'timestamp with time zone' só em UTC, e o Npgsql recusa o deslocamento −03:00 que o
    /// relógio da clínica entrega. Quem lê converte para Brasília com o IRelogio na hora de mostrar.
    /// Propriedade com conversão própria continua valendo (a do módulo vence a convenção).
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DataHoraEmUtc>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<DataHoraEmUtc>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema("cdml");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BancoCdml).Assembly);
    }
}
