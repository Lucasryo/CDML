using CDML.Infraestrutura.Persistencia;
using CDML.Infraestrutura.Persistencia.Acesso;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CDML.Testes.Acesso.Apoio;

/// <summary>Teste que só roda com um PostgreSQL de verdade (CDML_TESTES_POSTGRES). Sem a variável, aparece como pulado, nunca como verde.</summary>
public sealed class FatoComPostgresAttribute : FactAttribute
{
    public FatoComPostgresAttribute()
    {
        if (string.IsNullOrWhiteSpace(BancoDeTeste.ConexaoBase))
        {
            Skip = "Sem CDML_TESTES_POSTGRES: rode tools/postgres-local.sh (no CI, o serviço postgres do workflow).";
        }
    }
}

/// <summary>v117: a teoria que só roda com um PostgreSQL de verdade, como <see cref="FatoComPostgresAttribute"/>.</summary>
public sealed class TeoriaComPostgresAttribute : TheoryAttribute
{
    public TeoriaComPostgresAttribute()
    {
        if (string.IsNullOrWhiteSpace(BancoDeTeste.ConexaoBase))
        {
            Skip = "Sem CDML_TESTES_POSTGRES: rode tools/postgres-local.sh (no CI, o serviço postgres do workflow).";
        }
    }
}

/// <summary>
/// Um banco novo por teste, copiado de um modelo criado uma vez por rodada (EnsureCreated + o
/// gatilho da trilha). Copiar do modelo leva milissegundos; cada teste começa vazio e não vê o outro.
/// </summary>
public sealed class BancoDeTeste : IAsyncDisposable
{
    public static string? ConexaoBase => Environment.GetEnvironmentVariable("CDML_TESTES_POSTGRES");

    private static readonly SemaphoreSlim Trava = new(1, 1);
    private static string? _modelo;

    private BancoDeTeste(string nome, string conexao)
    {
        Nome = nome;
        Conexao = conexao;
    }

    public string Nome { get; }

    public string Conexao { get; }

    public static async Task<BancoDeTeste> CriarAsync()
    {
        var modelo = await ModeloAsync();
        var nome = "cdml_t_" + Guid.NewGuid().ToString("N")[..12];
        await ExecutarNoServidorAsync($"CREATE DATABASE \"{nome}\" TEMPLATE \"{modelo}\"");
        return new BancoDeTeste(nome, ConexaoPara(nome, pooling: true));
    }

    public BancoCdml NovoContexto() => new(new DbContextOptionsBuilder<BancoCdml>().UseNpgsql(Conexao).Options);

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await ExecutarNoServidorAsync($"DROP DATABASE IF EXISTS \"{Nome}\" WITH (FORCE)");
    }

    private static async Task<string> ModeloAsync()
    {
        await Trava.WaitAsync();
        try
        {
            if (_modelo is not null)
            {
                return _modelo;
            }

            var nome = "cdml_modelo_" + Guid.NewGuid().ToString("N")[..12];
            await ExecutarNoServidorAsync($"CREATE DATABASE \"{nome}\"");
            var opcoes = new DbContextOptionsBuilder<BancoCdml>().UseNpgsql(ConexaoPara(nome, pooling: false)).Options;
            await using (var banco = new BancoCdml(opcoes))
            {
                await banco.Database.EnsureCreatedAsync();
                await banco.Database.ExecuteSqlRawAsync(TrilhaSoAcrescenta.Criar);
            }

            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                try
                {
                    ExecutarNoServidorAsync($"DROP DATABASE IF EXISTS \"{nome}\" WITH (FORCE)").GetAwaiter().GetResult();
                }
                catch (NpgsqlException)
                {
                    // Servidor já fora do ar no fim da rodada: o modelo fica para a próxima limpeza.
                }
            };
            _modelo = nome;
            return nome;
        }
        finally
        {
            Trava.Release();
        }
    }

    private static string ConexaoPara(string banco, bool pooling) =>
        new NpgsqlConnectionStringBuilder(ConexaoBase) { Database = banco, Pooling = pooling }.ConnectionString;

    private static async Task ExecutarNoServidorAsync(string sql)
    {
        await using var conexao = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(ConexaoBase) { Pooling = false }.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        await comando.ExecuteNonQueryAsync();
    }
}
