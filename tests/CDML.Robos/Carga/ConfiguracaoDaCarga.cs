using System.Globalization;
using CDML.Robos.Apoio;

namespace CDML.Robos.Carga;

/// <summary>
/// A prova de carga (v98, dono 30/11/2026: "fluido com 10/15 usuários, sem trava de conexões, sem queda e sem loading com o
/// servidor ok"). Vai a um servidor DE FORA (a homologação), nunca à produção, e só com dados fictícios. Tudo vem de variável:
/// <list type="bullet">
/// <item><c>CDML_ROBOS=carga</c>: liga (fora de "todos": nunca roda junto dos outros robôs).</item>
/// <item><c>CDML_CARGA_ENDERECO</c>: o endereço da homologação (https://homolog.…). Outro endereço é recusado.</item>
/// <item><c>CDML_CARGA_CONTAS</c>: o caminho de um arquivo 0600 ou o próprio texto (segredo do CI), uma conta por linha,
/// <c>email&lt;TAB&gt;senha</c>. O perfil sai do e-mail (recepcao, consultorio, financeiro, gerente/master).</item>
/// <item><c>CDML_CARGA_USUARIOS</c> (padrão 15), <c>CDML_CARGA_MINUTOS</c> (padrão 10), <c>CDML_CARGA_META_MS</c> (p95, padrão 1500),
/// <c>CDML_CARGA_SAIDA</c> (padrão TestResults/carga).</item>
/// </list>
/// </summary>
public static class ConfiguracaoDaCarga
{
    public static string? Endereco => Ler("CDML_CARGA_ENDERECO")?.TrimEnd('/');

    public static int Usuarios => Inteiro("CDML_CARGA_USUARIOS", 15, 4, 40);

    public static TimeSpan Duracao => TimeSpan.FromMinutes(Inteiro("CDML_CARGA_MINUTOS", 10, 1, 60));

    public static int MetaDoP95EmMs => Inteiro("CDML_CARGA_META_MS", 1500, 100, 60_000);

    public static string PastaDeSaida => Path.GetFullPath(Ler("CDML_CARGA_SAIDA") ?? Path.Combine("TestResults", "carga"));

    /// <summary>O texto das contas: o arquivo apontado pela variável ou o próprio valor (segredo do CI).</summary>
    public static string? TextoDasContas
    {
        get
        {
            var valor = Ler("CDML_CARGA_CONTAS");
            if (valor is null) return null;
            if (File.Exists(valor)) return File.ReadAllText(valor);
            return valor.Contains('\t', StringComparison.Ordinal) || valor.Contains('\n', StringComparison.Ordinal) ? valor : null;
        }
    }

    /// <summary>
    /// Só a homologação (homolog.*) ou a própria máquina. A produção tem dados reais da clínica: nunca (dono, 21 e 23/11/2026).
    /// </summary>
    public static Uri EnderecoPermitido()
    {
        var endereco = Endereco ?? throw new InvalidOperationException("Defina CDML_CARGA_ENDERECO com o endereço da homologação.");
        var uri = new Uri(endereco, UriKind.Absolute);
        var host = uri.Host.ToLowerInvariant();
        var permitido = host.StartsWith("homolog.", StringComparison.Ordinal) || host is "localhost" or "127.0.0.1";
        return permitido
            ? uri
            : throw new InvalidOperationException($"A prova de carga só roda na homologação (homolog.*) ou na própria máquina; recusei {host}.");
    }

    public static IReadOnlyDictionary<PerfilDaCarga, Conta> Contas()
    {
        var texto = TextoDasContas ?? throw new InvalidOperationException("Defina CDML_CARGA_CONTAS (arquivo 0600 ou texto email<TAB>senha).");
        var contas = new Dictionary<PerfilDaCarga, Conta>();
        foreach (var linha in texto.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (linha.StartsWith('#')) continue;
            var partes = linha.Split(['\t', ' '], 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (partes.Length != 2) continue;
            var email = partes[0].ToLowerInvariant();
            PerfilDaCarga? perfil = email switch
            {
                _ when email.Contains("recepcao", StringComparison.Ordinal) => PerfilDaCarga.Recepcao,
                _ when email.Contains("consultorio", StringComparison.Ordinal) || email.Contains("profissional", StringComparison.Ordinal)
                       || email.Contains("medico", StringComparison.Ordinal) => PerfilDaCarga.Medico,
                _ when email.Contains("financeiro", StringComparison.Ordinal) => PerfilDaCarga.Financeiro,
                _ when email.Contains("gerente", StringComparison.Ordinal) || email.Contains("master", StringComparison.Ordinal) => PerfilDaCarga.Gestor,
                _ => null,
            };
            if (perfil is { } p) contas[p] = new Conta(partes[0], partes[1]);
        }

        return contas;
    }

    /// <summary>
    /// A mistura de perfis: 15 = 6 recepção, 6 médicos, 2 financeiro, 1 gestor (o pedido do Chefe); 20 = 8, 8, 3, 1.
    /// </summary>
    public static IReadOnlyList<PerfilDaCarga> Mistura(int usuarios)
    {
        var financeiro = Math.Max(1, (int)Math.Round(usuarios * 2 / 15.0, MidpointRounding.AwayFromZero));
        const int gestor = 1;
        var resto = usuarios - financeiro - gestor;
        var recepcao = (resto + 1) / 2;
        var medicos = resto - recepcao;
        var lista = new List<PerfilDaCarga>();
        // Intercalados, para a subida (um a cada poucos segundos) misturar os perfis desde o começo.
        var filas = new Queue<PerfilDaCarga>[]
        {
            new(Enumerable.Repeat(PerfilDaCarga.Recepcao, recepcao)),
            new(Enumerable.Repeat(PerfilDaCarga.Medico, medicos)),
            new(Enumerable.Repeat(PerfilDaCarga.Financeiro, financeiro)),
            new(Enumerable.Repeat(PerfilDaCarga.Gestor, gestor)),
        };
        while (filas.Any(f => f.Count > 0))
        {
            foreach (var f in filas.Where(f => f.Count > 0)) lista.Add(f.Dequeue());
        }

        return lista;
    }

    /// <summary>CDML_CARGA_TROCAR_SENHA=1: a conta com senha provisória troca por uma forte, que volta ao arquivo (só com arquivo).</summary>
    public static bool TrocarSenhaProvisoria =>
        Ler("CDML_CARGA_TROCAR_SENHA") == "1" && Ler("CDML_CARGA_CONTAS") is { } caminho && File.Exists(caminho);

    public static string SenhaForte()
    {
        const string letras = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        return "Carga-" + System.Security.Cryptography.RandomNumberGenerator.GetString(letras, 22);
    }

    /// <summary>Troca a senha daquela conta no arquivo das contas, que continua 0600. A senha nunca vai a log.</summary>
    public static void GuardarSenha(string email, string senha)
    {
        var caminho = Ler("CDML_CARGA_CONTAS")!;
        var linhas = File.ReadAllLines(caminho)
            .Select(l => l.Split(['\t', ' '], 2)[0].Trim().Equals(email, StringComparison.OrdinalIgnoreCase) ? $"{email}\t{senha}" : l)
            .ToArray();
        File.WriteAllLines(caminho, linhas);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(caminho, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private static int Inteiro(string nome, int padrao, int minimo, int maximo) =>
        int.TryParse(Ler(nome), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? Math.Clamp(v, minimo, maximo) : padrao;

    private static string? Ler(string nome) => Environment.GetEnvironmentVariable(nome) is { Length: > 0 } v ? v.Trim() : null;
}

public enum PerfilDaCarga
{
    Recepcao,
    Medico,
    Financeiro,
    Gestor,
}

/// <summary>Uma conta de teste. O ToString não mostra a senha (ela nunca vai a log nem a relatório).</summary>
public sealed record Conta(string Email, string Senha)
{
    public override string ToString() => Email;
}

/// <summary>Só com CDML_ROBOS=carga, o endereço e as contas; senão, pulado (o "dotnet test" de sempre não muda).</summary>
public sealed class FatoDaCargaAttribute : FactAttribute
{
    public FatoDaCargaAttribute()
    {
        Skip = !ConfiguracaoDosRobos.CargaLigada ? "Prova de carga desligada: defina CDML_ROBOS=carga."
            : ConfiguracaoDaCarga.Endereco is null ? "Prova de carga sem CDML_CARGA_ENDERECO (a homologação)."
            : ConfiguracaoDaCarga.TextoDasContas is null ? "Prova de carga sem CDML_CARGA_CONTAS (arquivo 0600 ou email<TAB>senha por linha)."
            : null;
    }
}
