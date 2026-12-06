using System.Diagnostics.Metrics;
using CDML.Infraestrutura;
using CDML.Infraestrutura.Persistencia;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CDML.Testes.Situacao;

/// <summary>
/// Metas de serviço: a consulta lenta no banco. Abaixo do limiar nada acontece; acima, conta em cdml.banco.lento e registra em
/// Warning SÓ a duração, o tipo do comando e a primeira tabela: nunca o texto, os parâmetros nem valor nenhum (LGPD). O último
/// teste prova no PostgreSQL de verdade que o AddInfraestrutura liga o interceptor e que o limiar vem da configuração.
/// </summary>
public class ConsultaLentaNoBancoTests
{
    /// <summary>Guarda o que foi registrado (nível e frase já montada).</summary>
    private sealed class RegistroGuardado : ILogger<ConsultaLentaNoBanco>, ILoggerProvider
    {
        public List<(LogLevel Nivel, string Frase)> Linhas { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Linhas) Linhas.Add((logLevel, formatter(state, exception)));
        }

        public ILogger CreateLogger(string categoryName) => categoryName.EndsWith(nameof(ConsultaLentaNoBanco), StringComparison.Ordinal) ? this : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        public void Dispose()
        {
        }
    }

    /// <summary>Ouve cdml.banco.lento e guarda a tabela de cada consulta lenta contada.</summary>
    private sealed class Ouvinte : IDisposable
    {
        private readonly MeterListener _ouvinte = new();

        public Ouvinte()
        {
            _ouvinte.InstrumentPublished = (i, o) =>
            {
                if (i.Meter.Name == ConsultaLentaNoBanco.NomeDoMedidor && i.Name == ConsultaLentaNoBanco.DasLentas) o.EnableMeasurementEvents(i);
            };
            _ouvinte.SetMeasurementEventCallback<long>((_, _, etiquetas, _) =>
            {
                foreach (var e in etiquetas)
                {
                    if (e.Key == "tabela" && e.Value is string t) lock (Tabelas) Tabelas.Add(t);
                }
            });
            _ouvinte.Start();
        }

        public List<string> Tabelas { get; } = [];

        public void Dispose() => _ouvinte.Dispose();
    }

    private static string TabelaUnica() => "tabela_do_teste_" + Guid.NewGuid().ToString("N")[..12];

    [Theory]
    [InlineData("SELECT a.\"Id\", a.\"Nome\" FROM cdml.acesso_usuarios AS a WHERE a.\"Id\" = @p0", "SELECT", "cdml.acesso_usuarios")]
    [InlineData("INSERT INTO cdml.\"ContasAPagar\" (\"Id\", \"Valor\") VALUES (@p0, @p1)", "INSERT", "cdml.contasapagar")]
    [InlineData("UPDATE \"cdml\".\"Agendamentos\" SET \"Situacao\" = @p0 WHERE \"Id\" = @p1", "UPDATE", "cdml.agendamentos")]
    [InlineData("DELETE FROM cdml.sessoes WHERE \"Expira\" < now()", "DELETE", "cdml.sessoes")]
    [InlineData("-- comentário do EF\nWITH t AS (SELECT 1) SELECT * FROM t", "WITH", "t")]
    [InlineData("select pg_sleep(0.2)", "SELECT", "(desconhecida)")]
    [InlineData("", "(desconhecida)", "(desconhecida)")]
    [InlineData(null, "(desconhecida)", "(desconhecida)")]
    public void Descreve_so_o_tipo_e_a_primeira_tabela(string? texto, string tipo, string tabela) =>
        ConsultaLentaNoBanco.Descrever(texto).Should().Be((tipo, tabela));

    [Fact]
    public void Valor_entre_aspas_simples_nunca_vira_tabela()
    {
        // Prova negativa (LGPD): um valor fictício com "from" e "join" dentro do literal não pode aparecer no registro.
        var (_, tabela) = ConsultaLentaNoBanco.Descrever("SELECT 'from Maria join Ficticia' AS x, n FROM cdml.pacientes WHERE nome = 'into Fulana'");
        tabela.Should().Be("cdml.pacientes");
        ConsultaLentaNoBanco.Descrever("SELECT 'from Maria sem fim").Tabela.Should().Be("(desconhecida)", "o literal sem fecho também sai");
    }

    [Fact]
    public void Abaixo_do_limiar_nada_acima_conta_e_registra_sem_o_texto_nem_os_parametros()
    {
        var registro = new RegistroGuardado();
        using var ouvinte = new Ouvinte();
        var interceptor = new ConsultaLentaNoBanco(registro, 500);
        var tabela = TabelaUnica();
        using var comando = new NpgsqlCommand($"SELECT * FROM cdml.{tabela} WHERE nome = @p0 AND cpf = '000.000.000-00'");
        comando.Parameters.AddWithValue("p0", "Maria Fictícia");

        interceptor.Ver(comando, TimeSpan.FromMilliseconds(499)).Should().BeFalse();
        interceptor.Ver(comando, TimeSpan.FromMilliseconds(500)).Should().BeTrue();
        interceptor.Ver(comando, TimeSpan.FromMilliseconds(1234.4)).Should().BeTrue();

        ouvinte.Tabelas.Count(t => t == $"cdml.{tabela}").Should().Be(2);
        registro.Linhas.Should().HaveCount(2).And.OnlyContain(l => l.Nivel == LogLevel.Warning);
        var frase = registro.Linhas[1].Frase;
        frase.Should().Contain("1234").And.Contain("SELECT").And.Contain($"cdml.{tabela}");
        foreach (var proibido in new[] { "Maria", "Fictícia", "000.000.000-00", "@p0", "nome", "WHERE" })
        {
            frase.Should().NotContain(proibido, "o registro leva só a duração e a tabela");
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Limiar_zero_ou_negativo_nao_desliga_vale_o_padrao(double limiar) =>
        new ConsultaLentaNoBanco(new RegistroGuardado(), limiar).LimiarMs.Should().Be(ConsultaLentaNoBanco.LimiarPadraoMs);

    [Fact]
    public void Sem_comando_nao_quebra() =>
        new ConsultaLentaNoBanco(new RegistroGuardado(), 10).Ver(null, TimeSpan.FromSeconds(1)).Should().BeTrue();

    [FatoComBanco]
    public async Task No_postgres_o_AddInfraestrutura_liga_o_interceptor_com_o_limiar_da_configuracao()
    {
        var registro = new RegistroGuardado();
        using var ouvinte = new Ouvinte();
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Clinica"] = Environment.GetEnvironmentVariable("CDML_TESTES_POSTGRES"),
            ["Banco:ConsultaLentaMs"] = "100",
        }).Build();
        var servicos = new ServiceCollection().AddLogging(l => l.AddProvider(registro));
        servicos.AddInfraestrutura(configuracao);
        await using var provedor = servicos.BuildServiceProvider();
        provedor.GetRequiredService<ConsultaLentaNoBanco>().LimiarMs.Should().Be(100);

        await using var escopo = provedor.CreateAsyncScope();
        var banco = escopo.ServiceProvider.GetRequiredService<BancoCdml>();
        var tabela = TabelaUnica();
        // O nome da tabela é do próprio teste (letras e números de um Guid), não vem de fora.
        string[] comandos = ["CREATE TEMP TABLE " + tabela + " (n int)", "INSERT INTO " + tabela + " SELECT 1 FROM pg_sleep(0.3)", "INSERT INTO " + tabela + " VALUES (2)"];
        await banco.Database.OpenConnectionAsync();   // a tabela temporária vive na conexão: uma só para os três comandos
        await banco.Database.ExecuteSqlRawAsync(comandos[0]);
        await banco.Database.ExecuteSqlRawAsync(comandos[1]);   // lenta: 300 ms > 100
        await banco.Database.ExecuteSqlRawAsync(comandos[2]);   // rápida: não conta

        ouvinte.Tabelas.Count(t => t == tabela).Should().Be(1, "só a consulta acima do limiar conta");
        registro.Linhas.Where(l => l.Frase.Contains(tabela, StringComparison.Ordinal)).Should().ContainSingle()
            .Which.Nivel.Should().Be(LogLevel.Warning);
    }

    [FatoComBanco]
    public async Task No_postgres_com_limiar_baixo_o_comando_e_o_que_falha_somam_em_Lentas_sem_SQL_nem_parametro_no_registro()
    {
        var registro = new RegistroGuardado();
        using var ouvinte = new Ouvinte();
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Clinica"] = Environment.GetEnvironmentVariable("CDML_TESTES_POSTGRES"),
            ["Banco:ConsultaLentaMs"] = "0.001",   // qualquer comando real passa do limiar
        }).Build();
        var servicos = new ServiceCollection().AddLogging(l => l.AddProvider(registro));
        servicos.AddInfraestrutura(configuracao);
        await using var provedor = servicos.BuildServiceProvider();
        provedor.GetRequiredService<ConsultaLentaNoBanco>().LimiarMs.Should().Be(0.001);

        await using var escopo = provedor.CreateAsyncScope();
        var banco = escopo.ServiceProvider.GetRequiredService<BancoCdml>();
        var tabela = TabelaUnica();
        var inexistente = tabela + "_nao_existe";
        const string Nome = "Maria Fictícia";
        const string Cpf = "000.000.000-00";
        await banco.Database.OpenConnectionAsync();   // a tabela temporária vive na conexão
#pragma warning disable EF1003 // o nome da tabela é gerado pelo próprio teste (TabelaUnica); os valores vão como parâmetro
        await banco.Database.ExecuteSqlRawAsync("CREATE TEMP TABLE " + tabela + " (nome text, cpf text)");
        // O nome da tabela é do próprio teste; os valores vão como parâmetro (@p0, @p1), como o EF manda.
        await banco.Database.ExecuteSqlRawAsync("INSERT INTO " + tabela + " (nome, cpf) VALUES ({0}, {1})", Nome, Cpf);
        var falha = async () => await banco.Database.ExecuteSqlRawAsync("SELECT nome FROM " + inexistente + " WHERE cpf = {0}", Cpf);
#pragma warning restore EF1003
        await falha.Should().ThrowAsync<PostgresException>("a tabela não existe: o comando falha no banco");

        ouvinte.Tabelas.Count(t => t == tabela).Should().Be(1, "o INSERT real passou do limiar e somou em cdml.banco.lento");
        ouvinte.Tabelas.Count(t => t == inexistente).Should().Be(1, "o comando que falhou também passa pelo interceptor e soma");
        var linhas = registro.Linhas.Where(l => l.Frase.Contains(tabela, StringComparison.Ordinal)).ToList();
        linhas.Should().HaveCount(2).And.OnlyContain(l => l.Nivel == LogLevel.Warning);
        linhas.Should().ContainSingle(l => l.Frase.Contains("INSERT em " + tabela + ";", StringComparison.Ordinal));
        linhas.Should().ContainSingle(l => l.Frase.Contains("SELECT em " + inexistente + ";", StringComparison.Ordinal));
        foreach (var (_, frase) in linhas)
        {
            foreach (var proibido in new[] { Nome, "Maria", Cpf, "@p0", "@p1", "$1", "VALUES", "WHERE", "nome", "cpf", "não existe", "does not exist", "42P01" })
            {
                frase.Should().NotContain(proibido, "o registro leva só a duração, o tipo e a tabela: nem o texto, nem parâmetro, nem a mensagem do erro");
            }
        }
    }
}
