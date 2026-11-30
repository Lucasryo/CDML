using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CDML.Robos.Apoio;

/// <summary>Um defeito achado por um robô, com o caminho para reproduzir.</summary>
/// <param name="Endereco">v97: o endereço da página na hora da falha (com o ?acao= e os outros parâmetros).</param>
/// <param name="Navegacoes">v97: as últimas navegações da aba (endereço a endereço, a página carregada de novo, a conexão do Blazor).</param>
public sealed record Achado(string Robo, string Tela, int Largura, IReadOnlyList<string> Problemas, IReadOnlyList<string> Passos, string? Captura,
    string? Endereco = null, IReadOnlyList<string>? Navegacoes = null);

/// <summary>
/// O relatório da rodada (relatorio.md e achados.json na pasta de saída e, no GitHub, o resumo da execução). Cada achado
/// traz a tela, a largura, o que deu errado, o passo a passo e a captura.
/// </summary>
public sealed class Relatorio(string pasta)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly JsonSerializerOptions Indentado = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly List<Achado> _achados = [];
    private readonly List<string> _notas = [];

    public string PastaDasCapturas { get; } = Directory.CreateDirectory(Path.Combine(pasta, "capturas")).FullName;

    public void Registrar(Achado achado)
    {
        lock (_achados)
        {
            _achados.Add(achado);
        }
    }

    /// <summary>Uma linha de contexto (semente, tempo, quantas telas passou), para repetir a rodada.</summary>
    public void Anotar(string nota)
    {
        lock (_notas)
        {
            _notas.Add(nota);
        }
    }

    public void Gravar()
    {
        var texto = new StringBuilder();
        texto.AppendLine("# Relatório dos robôs").AppendLine();
        foreach (var nota in _notas)
        {
            texto.AppendLine("- " + nota);
        }

        texto.AppendLine();
        if (_achados.Count == 0)
        {
            texto.AppendLine("Nenhum defeito achado nesta rodada.");
        }

        foreach (var (a, i) in _achados.Select((a, i) => (a, i + 1)))
        {
            texto.AppendLine(Inv, $"## {i}. {a.Robo} · `{a.Tela}` · {a.Largura} px").AppendLine();
            foreach (var p in a.Problemas)
            {
                texto.AppendLine("- " + p);
            }

            texto.AppendLine().AppendLine("Passo a passo:").AppendLine();
            foreach (var (passo, n) in a.Passos.Select((p, n) => (p, n + 1)))
            {
                texto.AppendLine(Inv, $"{n}. {passo}");
            }

            if (a.Endereco is not null)
            {
                texto.AppendLine().AppendLine(Inv, $"Endereço na falha: `{a.Endereco}`");
            }

            if (a.Navegacoes is { Count: > 0 } navegacoes)
            {
                texto.AppendLine().AppendLine("Últimas navegações:").AppendLine();
                foreach (var n in navegacoes)
                {
                    texto.AppendLine(Inv, $"- `{n}`");
                }
            }

            if (a.Captura is not null)
            {
                texto.AppendLine().AppendLine(Inv, $"Captura: `capturas/{Path.GetFileName(a.Captura)}`");
            }

            texto.AppendLine();
        }

        File.WriteAllText(Path.Combine(pasta, "relatorio.md"), texto.ToString());

        // O mesmo, para máquina: tools/robos-para-issues.py transforma cada achado numa issue (ou num comentário na que já existe).
        var json = new
        {
            notas = _notas,
            achados = _achados.Select(a => new
            {
                robo = a.Robo,
                tela = a.Tela,
                largura = a.Largura,
                problemas = a.Problemas,
                passos = a.Passos,
                captura = a.Captura is null ? null : "capturas/" + Path.GetFileName(a.Captura),
                endereco = a.Endereco,
                navegacoes = a.Navegacoes ?? [],
            }),
        };
        File.WriteAllText(Path.Combine(pasta, "achados.json"), JsonSerializer.Serialize(json, Indentado));
        if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } resumo)
        {
            File.AppendAllText(resumo, texto.ToString());
        }
    }
}
