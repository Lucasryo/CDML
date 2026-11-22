namespace CDML.Robos.Apoio;

/// <summary>
/// Tudo o que liga e regula os robôs vem de variável de ambiente; nada aqui aponta para máquina de verdade.
/// <list type="bullet">
/// <item><c>CDML_ROBOS</c>: <c>roteiro</c>, <c>explorador</c> ou <c>todos</c>. Sem ela, os robôs aparecem como pulados.
/// <c>treinamento</c> liga só a captura dos vídeos de treinamento (nunca entra em <c>todos</c> nem no CI).</item>
/// <item><c>CDML_TREINAMENTO</c>: a pasta do treinamento (roteiros/ e capturas/), fora do repositório.</item>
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

    /// <summary>A captura dos vídeos de treinamento: só com CDML_ROBOS=treinamento, de propósito fora de "todos".</summary>
    public static bool TreinamentoLigado => Modo is "treinamento";

    public static bool AlgumLigado => RoteiroLigado || ExploradorLigado || TreinamentoLigado;

    /// <summary>A pasta do treinamento (roteiros/&lt;perfil&gt;/&lt;id&gt;.json e capturas/&lt;id&gt;/), fora do repositório.</summary>
    public static string? PastaDoTreinamento => Ler("CDML_TREINAMENTO");

    /// <summary>Só estes roteiros (ids ou pastas de perfil, separados por vírgula). Sem ela, todos os que mudaram desde a última captura.</summary>
    public static IReadOnlyList<string> RoteirosEscolhidos =>
        Ler("CDML_TREINAMENTO_ROTEIROS")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

    /// <summary>
    /// A hora da clínica nas capturas de treinamento (Previa__Agora, hora de Brasília): CDML_TREINAMENTO_AGORA, ou a próxima
    /// terça-feira às 9h40 (dia útil comum, agenda cheia, ninguém atrasado horas).
    /// </summary>
    public static string AgoraDoTreinamento
    {
        get
        {
            if (Ler("CDML_TREINAMENTO_AGORA") is { } escolhida) return escolhida;
            var hoje = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
            var terca = hoje.AddDays(1);
            while (terca.DayOfWeek != DayOfWeek.Tuesday) terca = terca.AddDays(1);
            return terca.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + "T09:40";
        }
    }

    /// <summary>
    /// Quanto o relógio da clínica (Previa__Agora) está à frente do de verdade; zero fora do treinamento. O código do aplicativo
    /// autenticador sai deste relógio, porque o servidor confere o código pela hora da clínica.
    /// </summary>
    public static TimeSpan DeslocamentoDoRelogio { get; internal set; }

    /// <summary>A hora que o servidor dos robôs considera "agora".</summary>
    public static DateTimeOffset AgoraDaClinica => DateTimeOffset.UtcNow + DeslocamentoDoRelogio;

    /// <summary>CDML_TREINAMENTO_REFAZER=1: captura de novo mesmo os roteiros que não mudaram.</summary>
    public static bool RefazerTreinamento => Ler("CDML_TREINAMENTO_REFAZER") is "1" or "sim";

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

/// <summary>A captura dos roteiros de treinamento. Sem CDML_ROBOS=treinamento, sem a pasta e sem o PostgreSQL, aparece como pulada.</summary>
public sealed class FatoDoTreinamentoAttribute : FactAttribute
{
    public FatoDoTreinamentoAttribute()
    {
        Skip = FatoDoRoteiroAttribute.MotivoParaPular(ConfiguracaoDosRobos.TreinamentoLigado, "treinamento")
               ?? (ConfiguracaoDosRobos.PastaDoTreinamento is null ? "Sem a pasta do treinamento: defina CDML_TREINAMENTO." : null);
    }
}

/// <summary>O passeio do robô explorador. Sem CDML_ROBOS=explorador (ou todos) e sem o PostgreSQL, aparece como pulado.</summary>
public sealed class FatoDoExploradorAttribute : FactAttribute
{
    public FatoDoExploradorAttribute()
    {
        Skip = FatoDoRoteiroAttribute.MotivoParaPular(ConfiguracaoDosRobos.ExploradorLigado, "explorador");
    }
}
