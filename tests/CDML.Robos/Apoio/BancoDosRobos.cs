using CDML.Infraestrutura.Persistencia;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CDML.Robos.Apoio;

/// <summary>Um banco novo por rodada, pelas MIGRAÇÕES (o mesmo caminho da clínica), apagado no fim.</summary>
public sealed class BancoDosRobos : IAsyncDisposable
{
    private readonly string _base;

    private BancoDosRobos(string @base, string nome, string conexao)
    {
        _base = @base;
        Nome = nome;
        Conexao = conexao;
    }

    public string Nome { get; }

    public string Conexao { get; }

    public static async Task<BancoDosRobos> CriarAsync(string conexaoBase)
    {
        var nome = "cdml_robos_" + Guid.NewGuid().ToString("N")[..12];
        await ExecutarAsync(conexaoBase, $"CREATE DATABASE \"{nome}\"");
        var conexao = new NpgsqlConnectionStringBuilder(conexaoBase) { Database = nome }.ConnectionString;
        await using (var banco = new BancoCdml(new DbContextOptionsBuilder<BancoCdml>().UseNpgsql(conexao).Options))
        {
            await banco.Database.MigrateAsync();
        }

        return new BancoDosRobos(conexaoBase, nome, conexao);
    }

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await ExecutarAsync(_base, $"DROP DATABASE IF EXISTS \"{Nome}\" WITH (FORCE)");
    }

    private static async Task ExecutarAsync(string conexao, string sql)
    {
        await using var c = new NpgsqlConnection(conexao);
        await c.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, c);
        await comando.ExecuteNonQueryAsync();
    }
}
