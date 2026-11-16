namespace CDML.Robos.Apoio;

/// <summary>
/// Tudo o que liga e regula os robôs vem de variável de ambiente; nada aqui aponta para máquina de verdade.
/// <list type="bullet">
/// <item><c>CDML_ROBOS</c>: <c>roteiro</c>, <c>explorador</c> ou <c>todos</c>. Sem ela, os robôs aparecem como pulados.</item>
/// <item><c>CDML_TESTES_POSTGRES</c>: o servidor PostgreSQL de teste (o mesmo dos testes de banco). Cada rodada cria e apaga o seu banco.</item>
/// <item><c>CDML_ROBOS_MINUTOS</c>: quanto tempo o explorador passeia (padrão 5).</item>
/// <item><c>CDML_ROBOS_SEMENTE</c>: repete um passeio do explorador (aparece no relatório de cada rodada).</item>
/// <item><c>CDML_ROBOS_SAIDA</c>: onde ficam relatório, capturas e o registro do servidor (padrão <c>TestResults/robos</c> na raiz).</item>
/// </list>
/// </summary>
public static class ConfiguracaoDosRobos
{
    public static string? Modo => Ler("CDML_ROBOS")?.ToLowerInvariant();

    public static bool RoteiroLigado => Modo is "roteiro" or "todos";

    public static bool ExploradorLigado => Modo is "explorador" or "todos";

    public static bool AlgumLigado => RoteiroLigado || ExploradorLigado;

    public static string? ConexaoDoPostgres => Ler("CDML_TESTES_POSTGRES");

    public static TimeSpan TempoDoExplorador =>
        TimeSpan.FromMinutes(double.TryParse(Ler("CDML_ROBOS_MINUTOS"), System.Globalization.CultureInfo.InvariantCulture, out var m) && m > 0 ? m : 5);

    public static int Semente => int.TryParse(Ler("CDML_ROBOS_SEMENTE"), out var s) ? s : Random.Shared.Next(1, 1_000_000);

    public static string PastaDeSaida
    {
        get
        {
            var pasta = Ler("CDML_ROBOS_SAIDA") ?? Path.Combine(RaizDoRepositorio, "TestResults", "robos");
            Directory.CreateDirectory(pasta);
            return pasta;
        }
    }

    /// <summary>A pasta com o CDML.sln, subindo a partir de onde os testes rodam.</summary>
    public static string RaizDoRepositorio
    {
        get
        {
            var pasta = new DirectoryInfo(AppContext.BaseDirectory);
            while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "CDML.sln")))
            {
                pasta = pasta.Parent;
            }

            return pasta?.FullName ?? throw new InvalidOperationException("Não achei o CDML.sln acima de " + AppContext.BaseDirectory);
        }
    }

    /// <summary>Debug ou Release: a mesma configuração em que os robôs foram compilados, para o "dotnet run --no-build" achar a aplicação.</summary>
    public static string ConfiguracaoDoBuild =>
        AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ? "Release" : "Debug";

    private static string? Ler(string nome) => Environment.GetEnvironmentVariable(nome) is { Length: > 0 } v ? v.Trim() : null;
}

/// <summary>Um passo do robô do roteiro. Sem CDML_ROBOS=roteiro (ou todos) e sem o PostgreSQL, aparece como pulado, nunca como verde.</summary>
public sealed class FatoDoRoteiroAttribute : FactAttribute
{
    public FatoDoRoteiroAttribute()
    {
        Skip = MotivoParaPular(ConfiguracaoDosRobos.RoteiroLigado, "roteiro");
    }

    internal static string? MotivoParaPular(bool ligado, string modo) =>
        !ligado ? $"Robô desligado: defina CDML_ROBOS={modo} (ou todos)."
        : ConfiguracaoDosRobos.ConexaoDoPostgres is null ? "Robô sem banco: defina CDML_TESTES_POSTGRES (tools/postgres-local.sh)."
        : null;
}

/// <summary>O passeio do robô explorador. Sem CDML_ROBOS=explorador (ou todos) e sem o PostgreSQL, aparece como pulado.</summary>
public sealed class FatoDoExploradorAttribute : FactAttribute
{
    public FatoDoExploradorAttribute()
    {
        Skip = FatoDoRoteiroAttribute.MotivoParaPular(ConfiguracaoDosRobos.ExploradorLigado, "explorador");
    }
}
