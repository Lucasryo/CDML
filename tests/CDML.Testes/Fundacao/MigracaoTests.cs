using CDML.Infraestrutura.Persistencia;
using CDML.Testes.Acesso.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CDML.Testes.Fundacao;

/// <summary>
/// Os testes das frentes criam o banco com EnsureCreated; produção sobe pelas migrações. Aqui se prova
/// que as migrações, aplicadas num banco vazio, chegam ao MESMO modelo e trazem o SQL escrito à mão.
/// </summary>
public class MigracaoTests
{
    [Fact]
    public void Nenhuma_mudanca_no_modelo_ficou_sem_migracao()
    {
        using var banco = new BancoCdml(new DbContextOptionsBuilder<BancoCdml>().UseNpgsql("Host=desenho;Database=cdml").Options);
        var servicos = ((Microsoft.EntityFrameworkCore.Infrastructure.IInfrastructure<IServiceProvider>)banco).Instance;
        var diferencas = servicos.GetRequiredService<IMigrationsModelDiffer>();
        var modelo = servicos.GetRequiredService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model;
        var snapshot = servicos.GetRequiredService<IMigrationsAssembly>().ModelSnapshot;

        snapshot.Should().NotBeNull("a pasta Persistencia/Migracoes precisa existir");
        var inicializado = servicos.GetRequiredService<Microsoft.EntityFrameworkCore.Infrastructure.IModelRuntimeInitializer>()
            .Initialize(snapshot!.Model, designTime: true, validationLogger: null);
        diferencas.GetDifferences(inicializado.GetRelationalModel(), modelo.GetRelationalModel())
            .Should().BeEmpty("mudança no mapeamento pede migração nova: dotnet ef migrations add Nome -p src/CDML.Infraestrutura -s src/CDML.Infraestrutura");
    }

    [FatoComPostgres]
    public async Task Migracoes_sobem_num_banco_vazio_e_a_trilha_so_acrescenta()
    {
        var nome = "cdml_mig_" + Guid.NewGuid().ToString("N")[..12];
        var baseConexao = BancoDeTeste.ConexaoBase!;
        await ExecutarAsync(baseConexao, $"CREATE DATABASE \"{nome}\"");
        try
        {
            var conexao = new NpgsqlConnectionStringBuilder(baseConexao) { Database = nome, Pooling = false }.ConnectionString;
            await using (var banco = new BancoCdml(new DbContextOptionsBuilder<BancoCdml>().UseNpgsql(conexao).Options))
            {
                await banco.Database.MigrateAsync();
                (await banco.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
            }

            await using var conexaoAberta = new NpgsqlConnection(conexao);
            await conexaoAberta.OpenAsync();
            await using var comando = new NpgsqlCommand(
                "SELECT count(*) FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid JOIN pg_namespace n ON n.oid = c.relnamespace " +
                "WHERE n.nspname = 'cdml' AND c.relname = 'acesso_trilha' AND NOT t.tgisinternal", conexaoAberta);
            ((long)(await comando.ExecuteScalarAsync())!).Should().BeGreaterThan(0, "a migração aplica TrilhaSoAcrescenta.Criar");
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await ExecutarAsync(baseConexao, $"DROP DATABASE IF EXISTS \"{nome}\" WITH (FORCE)");
        }
    }

    private static async Task ExecutarAsync(string baseConexao, string sql)
    {
        await using var conexao = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(baseConexao) { Pooling = false }.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        await comando.ExecuteNonQueryAsync();
    }
}
