using CDML.Infraestrutura.Persistencia;
using CDML.Testes.Acesso.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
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
        var pendentes = MudancasSemMigracao();
        if (MigracaoFicaParaAIntegracao())
        {
            // PR de frente (decisão de 18/11: ninguém gera migração; o Chefe gera uma por integração). Aqui só se aceita o que
            // acrescenta, e a lista sai no log do CI: é a lista de tabelas e colunas que o PR declara.
            var proibidas = pendentes.Where(o => !Aditiva(o)).Select(Descrever).ToList();
            Console.WriteLine(pendentes.Count == 0 ? "Migração pendente: nenhuma." : "Migração pendente (gerar na integração):\n  " + string.Join("\n  ", pendentes.Select(Descrever)));
            proibidas.Should().BeEmpty("no PR de frente a mudança no banco só acrescenta (tabela, coluna, índice, chave); renomear ou remover pede plano e aviso (CLAUDE.md, DX 6)");
            return;
        }

        pendentes.Select(Descrever).Should().BeEmpty("mudança no mapeamento pede migração nova: dotnet ef migrations add Nome -p src/CDML.Infraestrutura -s src/CDML.Infraestrutura");
    }

    /// <summary>
    /// A migração é exigida na main e nas branches de integração (integracao/...). Em PR de frente contra a main, a mudança
    /// aditiva fica pendente para a integração. Fora do CI (sem GITHUB_EVENT_NAME), vale o mesmo que no PR.
    /// </summary>
    internal static bool MigracaoFicaParaAIntegracao(string? evento = null, string? branch = null)
    {
        evento ??= Environment.GetEnvironmentVariable("GITHUB_EVENT_NAME");
        branch ??= Environment.GetEnvironmentVariable("GITHUB_HEAD_REF") is { Length: > 0 } h ? h : Environment.GetEnvironmentVariable("GITHUB_REF_NAME");
        if (string.IsNullOrEmpty(evento))
        {
            return true;
        }

        return evento == "pull_request" && !(branch ?? string.Empty).StartsWith("integracao/", StringComparison.Ordinal);
    }

    internal static bool Aditiva(MigrationOperation o) => o is CreateTableOperation or AddColumnOperation or CreateIndexOperation
        or AddForeignKeyOperation or AddPrimaryKeyOperation or AddUniqueConstraintOperation or AddCheckConstraintOperation
        or EnsureSchemaOperation or CreateSequenceOperation;

    private static string Descrever(MigrationOperation o) => o switch
    {
        CreateTableOperation t => $"tabela nova {t.Name} ({string.Join(", ", t.Columns.Select(c => c.Name))})",
        AddColumnOperation c => $"coluna nova {c.Table}.{c.Name} ({c.ClrType.Name}{(c.IsNullable ? ", opcional" : ", obrigatória")})",
        CreateIndexOperation i => $"índice {i.Name} em {i.Table}",
        AddForeignKeyOperation f => $"chave estrangeira {f.Name} em {f.Table}",
        _ => o.GetType().Name.Replace("Operation", string.Empty, StringComparison.Ordinal),
    };

    private static IReadOnlyList<MigrationOperation> MudancasSemMigracao()
    {
        using var banco = new BancoCdml(new DbContextOptionsBuilder<BancoCdml>().UseNpgsql("Host=desenho;Database=cdml").Options);
        var servicos = ((Microsoft.EntityFrameworkCore.Infrastructure.IInfrastructure<IServiceProvider>)banco).Instance;
        var diferencas = servicos.GetRequiredService<IMigrationsModelDiffer>();
        var modelo = servicos.GetRequiredService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model;
        var snapshot = servicos.GetRequiredService<IMigrationsAssembly>().ModelSnapshot;

        snapshot.Should().NotBeNull("a pasta Persistencia/Migracoes precisa existir");
        var inicializado = servicos.GetRequiredService<Microsoft.EntityFrameworkCore.Infrastructure.IModelRuntimeInitializer>()
            .Initialize(snapshot!.Model, designTime: true, validationLogger: null);
        return diferencas.GetDifferences(inicializado.GetRelationalModel(), modelo.GetRelationalModel());
    }

    [Theory]
    [InlineData("pull_request", "consultorio/procedimentos", true)]
    [InlineData("pull_request", "integracao/v12", false)]
    [InlineData("push", "main", false)]
    [InlineData(null, null, true)]
    public void A_migracao_e_exigida_na_main_e_na_integracao(string? evento, string? branch, bool ficaParaAIntegracao)
    {
        if (evento is null)
        {
            // Fora do CI: o teste lê o ambiente; só confere quando de fato não é CI.
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GITHUB_EVENT_NAME"))) return;
            MigracaoFicaParaAIntegracao().Should().Be(ficaParaAIntegracao);
            return;
        }

        MigracaoFicaParaAIntegracao(evento, branch).Should().Be(ficaParaAIntegracao);
    }

    [Fact]
    public void So_o_que_acrescenta_passa_no_pr_de_frente()
    {
        Aditiva(new CreateTableOperation { Name = "x" }).Should().BeTrue();
        Aditiva(new AddColumnOperation { Name = "c", Table = "x" }).Should().BeTrue();
        Aditiva(new DropColumnOperation { Name = "c", Table = "x" }).Should().BeFalse();
        Aditiva(new RenameColumnOperation { Name = "c", NewName = "d", Table = "x" }).Should().BeFalse();
        Aditiva(new AlterColumnOperation { Name = "c", Table = "x" }).Should().BeFalse();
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
            // CI (20/11): no runner de 2 núcleos, com a suíte em paralelo, um passo da migração passava dos 30 s padrão do comando
            // ("Timeout during reading attempt"). O teste prova que as migrações sobem, não quanto tempo levam.
            await using (var banco = new BancoCdml(new DbContextOptionsBuilder<BancoCdml>().UseNpgsql(conexao, o => o.CommandTimeout(300)).Options))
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

    /// <summary>
    /// Publicação da v113 (05/12): na produção o usuário do banco se chama cdml, como o schema. O registro das migrações nasceu
    /// em public (o schema cdml ainda não existia) e, com o EF 10, o nome solto passou a apontar para o schema cdml: a migração
    /// não achou o registro, criou outro vazio e tentou aplicar tudo de novo ("relation acesso_perfis already exists").
    /// Aqui o banco fica como o da produção (registro em public, caminho de busca começando por cdml, falta só a última migração).
    /// </summary>
    [FatoComPostgres]
    public async Task Banco_ja_migrado_com_o_registro_em_public_recebe_so_a_migracao_que_falta()
    {
        var nome = "cdml_mig_" + Guid.NewGuid().ToString("N")[..12];
        var baseConexao = BancoDeTeste.ConexaoBase!;
        await ExecutarAsync(baseConexao, $"CREATE DATABASE \"{nome}\"");
        try
        {
            var conexao = new NpgsqlConnectionStringBuilder(baseConexao) { Database = nome, Pooling = false, CommandTimeout = 300 }.ConnectionString;
            string ultima;
            await using (var banco = new BancoCdml(new DbContextOptionsBuilder<BancoCdml>().UseNpgsql(conexao, BancoCdmlNoDesenho.RegistroDasMigracoes).Options))
            {
                await banco.Database.MigrateAsync();
                var aplicadas = (await banco.Database.GetAppliedMigrationsAsync()).ToList();
                ultima = aplicadas[^1];
                // Sem a última migração, qualquer que seja ela: o próprio Down a desfaz (v114: antes o teste apagava à mão só o que
                // a v113 criava, e a migração seguinte já não subia de novo).
                await Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<IMigrator>(banco).MigrateAsync(aplicadas[^2]);
            }

            // Como a produção antes da última versão: sem a última migração, e o nome solto apontando primeiro para o schema cdml.
            await ExecutarAsync(conexao, $"ALTER DATABASE \"{nome}\" SET search_path = cdml, public; " +
                // A sobra da tentativa de 05/12: um registro VAZIO no schema cdml. Não pode ser ele o lido.
                "CREATE TABLE cdml.\"__EFMigrationsHistory\" (\"MigrationId\" varchar(150) PRIMARY KEY, \"ProductVersion\" varchar(32) NOT NULL)");
            (await ContarAsync(conexao, "SELECT count(*) FROM public.\"__EFMigrationsHistory\"")).Should().BeGreaterThan(40);

            await using (var banco = new BancoCdml(new DbContextOptionsBuilder<BancoCdml>().UseNpgsql(conexao, BancoCdmlNoDesenho.RegistroDasMigracoes).Options))
            {
                (await banco.Database.GetPendingMigrationsAsync()).Should().Equal([ultima], "só a última falta: o registro em public foi achado");
                await banco.Database.MigrateAsync();
                (await banco.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
            }

            (await ContarAsync(conexao, "SELECT count(*) FROM cdml.\"__EFMigrationsHistory\"")).Should().Be(0, "a sobra vazia continua vazia: ninguém a usa");
            (await ContarAsync(conexao, $"SELECT count(*) FROM public.\"__EFMigrationsHistory\" WHERE \"MigrationId\" = '{ultima}'")).Should().Be(1, "a última entrou no registro de public");
            (await ContarAsync(conexao, "SELECT count(*) FROM pg_tables WHERE schemaname = 'cdml' AND tablename = 'ErrosDoSistema'")).Should().Be(1);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await ExecutarAsync(baseConexao, $"DROP DATABASE IF EXISTS \"{nome}\" WITH (FORCE)");
        }
    }

    private static async Task<long> ContarAsync(string conexao, string sql)
    {
        await using var aberta = new NpgsqlConnection(conexao);
        await aberta.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, aberta);
        return (long)(await comando.ExecuteScalarAsync())!;
    }

    private static async Task ExecutarAsync(string baseConexao, string sql)
    {
        await using var conexao = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(baseConexao) { Pooling = false }.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        await comando.ExecuteNonQueryAsync();
    }
}
