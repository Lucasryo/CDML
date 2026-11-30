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

    /// <summary>O robô das mudanças (CI do PR): só com CDML_ROBOS=mudancas, de propósito fora de "todos" (precisa da lista de telas).</summary>
    public static bool MudancasLigado => Modo is "mudancas";

    /// <summary>As telas do PR (tools/rotas-das-mudancas.py), separadas por vírgula, na ordem de prioridade.</summary>
    public static IReadOnlyList<string> RotasDasMudancas =>
        Ler("CDML_ROBOS_ROTAS")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList() ?? [];

    /// <summary>
    /// O orçamento do robô das mudanças, contado do começo do processo de teste (subida do servidor e do navegador inclusive):
    /// CDML_MUDANCAS_SEGUNDOS, padrão 270 (4min30; o passo do CI tem 5 min).
    /// </summary>
    public static TimeSpan OrcamentoDasMudancas =>
        TimeSpan.FromSeconds(double.TryParse(Ler("CDML_MUDANCAS_SEGUNDOS"), System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0 ? s : 270);

    /// <summary>A prova de carga (v98): só com CDML_ROBOS=carga, de propósito fora de "todos" (vai a um servidor de fora, não à prévia).</summary>
    public static bool CargaLigada => Modo is "carga";

    /// <summary>A carga em toda rodada (v98-2, item 2): o sistema de verdade sobre um banco fictício do próprio CI, sem homologação.</summary>
    public static bool CargaNoCiLigada => Modo is "carga-ci";

    public static bool AlgumLigado => RoteiroLigado || ExploradorLigado || TreinamentoLigado || MudancasLigado;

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
    /// Lição 1 do CI (Shared/CDML/LICOES-DO-CI.md: "o robô não pode depender do dia nem da hora"): CDML_RELOGIO fixa o relógio da
    /// clínica (Previa__Agora) num momento difícil, para o lote "robôs no relógio" do CI: <c>sexta-17h</c> (fim da semana, quase sem
    /// vaga), <c>domingo-10h</c> (a clínica fechada), <c>util-23h</c> (dia útil à noite, o dia já sem horário) ou uma data
    /// <c>aaaa-MM-ddTHH:mm</c> (hora de Brasília). O próximo dia daquele tipo a partir de hoje (as sementes da prévia são relativas a
    /// hoje). Nulo: o relógio de verdade.
    /// </summary>
    public static string? RelogioFixo => Ler("CDML_RELOGIO") is { } momento ? MomentoDoRelogio(momento, DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3))) : null;

    /// <summary>"sexta-17h" e os outros momentos nomeados em "aaaa-MM-ddTHH:mm"; uma data já nesse formato passa como veio.</summary>
    public static string MomentoDoRelogio(string momento, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(momento);
        (DayOfWeek[] Dias, string Hora)? escolha = momento.Trim().ToLowerInvariant() switch
        {
            "sexta-17h" => ([DayOfWeek.Friday], "17:00"),
            "domingo-10h" => ([DayOfWeek.Sunday], "10:00"),
            // Quarta: dia útil comum, longe do fim de semana (sexta já tem o próprio momento).
            "util-23h" => ([DayOfWeek.Wednesday], "23:00"),
            _ => null,
        };
        if (escolha is not { } e)
        {
            return DateTime.TryParseExact(momento, "yyyy-MM-dd'T'HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _)
                ? momento
                : throw new InvalidOperationException($"CDML_RELOGIO inválido: \"{momento}\" (use sexta-17h, domingo-10h, util-23h ou aaaa-MM-ddTHH:mm).");
        }

        var dia = hoje.AddDays(1);
        while (!e.Dias.Contains(dia.DayOfWeek)) dia = dia.AddDays(1);
        return dia.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + "T" + e.Hora;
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

/// <summary>O robô das mudanças. Sem CDML_ROBOS=mudancas e sem o PostgreSQL, aparece como pulado.</summary>
public sealed class FatoDasMudancasAttribute : FactAttribute
{
    public FatoDasMudancasAttribute()
    {
        Skip = FatoDoRoteiroAttribute.MotivoParaPular(ConfiguracaoDosRobos.MudancasLigado, "mudancas");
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
