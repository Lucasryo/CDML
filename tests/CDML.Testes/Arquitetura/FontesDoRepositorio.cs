using System.Text;
using FluentAssertions;

namespace CDML.Testes.Arquitetura;

/// <summary>
/// Apoio das funções de aptidão (os testes de arquitetura): acha a raiz do repositório, lista os fontes de um projeto
/// e tira os comentários, para que uma regra citada num comentário ("nada de Task.WhenAll") não reprove o arquivo.
/// </summary>
internal static class FontesDoRepositorio
{
    /// <summary>A pasta que tem o CDML.sln, subindo a partir de onde o teste roda.</summary>
    public static string Raiz()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "CDML.sln")))
        {
            raiz = raiz.Parent;
        }

        raiz.Should().NotBeNull("o teste roda dentro do repositório");
        return raiz!.FullName;
    }

    /// <summary>Os fontes de uma pasta de <c>src/</c> com as extensões pedidas, sem bin e obj, com o caminho relativo à raiz (com /).</summary>
    public static IReadOnlyList<(string Relativo, string Completo)> Fontes(string projeto, params string[] extensoes)
    {
        var raiz = Raiz();
        var pasta = Path.Combine(raiz, "src", projeto);
        Directory.Exists(pasta).Should().BeTrue($"a pasta src/{projeto} existe");
        var separador = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(pasta, "*", SearchOption.AllDirectories)
            .Where(f => extensoes.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Where(f => !f.Contains($"{separador}obj{separador}", StringComparison.Ordinal) && !f.Contains($"{separador}bin{separador}", StringComparison.Ordinal))
            .Select(f => (Path.GetRelativePath(raiz, f).Replace(separador, '/'), f))
            .OrderBy(f => f.Item1, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// O texto do fonte sem comentários (<c>//</c>, <c>/* */</c> e, no Razor, <c>@* *@</c>). Textos entre aspas ficam: um nome
    /// de operadora num <c>if (nome == "...")</c> é exatamente o que se procura. As quebras de linha ficam, para o número da
    /// linha do achado continuar certo. É uma leitura simples (não um compilador): serve às regras daqui, não a tudo.
    /// No Razor (<paramref name="razor"/>), <c>//</c> só é comentário no começo da linha ou depois de <c>; { } ) ,</c>: no markup
    /// ele é texto (<c>https://...</c>, "a // b") e, lido como comentário, escondia das regras o resto da linha (revisão do PR #24).
    /// </summary>
    public static string SemComentarios(string texto, bool razor = false)
    {
        var saida = new StringBuilder(texto.Length);
        var i = 0;
        while (i < texto.Length)
        {
            var c = texto[i];
            var proximo = i + 1 < texto.Length ? texto[i + 1] : '\0';
            if (c == '/' && proximo == '/' && (!razor || ComecaComentarioNoRazor(texto, i)))
            {
                while (i < texto.Length && texto[i] != '\n') i++;
                continue;
            }

            if ((c == '/' && proximo == '*') || (c == '@' && proximo == '*'))
            {
                var fim = c == '/' ? "*/" : "*@";
                var achado = texto.IndexOf(fim, i + 2, StringComparison.Ordinal);
                var ate = achado < 0 ? texto.Length : achado + 2;
                saida.Append('\n', texto.AsSpan(i, ate - i).Count('\n'));
                i = ate;
                continue;
            }

            if (c == '"')
            {
                i = CopiarTexto(texto, i, saida);
                continue;
            }

            if (c == '\'' && i + 2 < texto.Length && (texto[i + 1] == '\\' || texto[i + 2] == '\''))
            {
                // Caractere solto ('"', '\'', 'a'): copia inteiro, para a aspa dentro dele não abrir um texto.
                var fim = texto.IndexOf('\'', texto[i + 1] == '\\' ? i + 3 : i + 2);
                var ate = fim < 0 ? texto.Length : fim + 1;
                saida.Append(texto, i, ate - i);
                i = ate;
                continue;
            }

            saida.Append(c);
            i++;
        }

        return saida.ToString();
    }

    /// <summary>O texto de um fonte sem comentários, no modo do tipo do arquivo (<c>.razor</c> ou C#).</summary>
    public static string SemComentariosDe(string caminho) =>
        SemComentarios(File.ReadAllText(caminho), caminho.EndsWith(".razor", StringComparison.OrdinalIgnoreCase));

    /// <summary>No Razor, o <c>//</c> na posição <paramref name="i"/> abre comentário? Só no começo da linha ou depois de código.</summary>
    private static bool ComecaComentarioNoRazor(string texto, int i)
    {
        var j = i - 1;
        while (j >= 0 && texto[j] is ' ' or '\t' or '\r') j--;
        return j < 0 || texto[j] is '\n' or ';' or '{' or '}' or ')' or ',';
    }

    /// <summary>Copia um texto entre aspas (comum, verbatim <c>@"..."</c> ou bruto <c>"""..."""</c>) e devolve onde ele acaba.</summary>
    private static int CopiarTexto(string texto, int inicio, StringBuilder saida)
    {
        if (string.CompareOrdinal(texto, inicio, "\"\"\"", 0, 3) == 0)
        {
            var fimBruto = texto.IndexOf("\"\"\"", inicio + 3, StringComparison.Ordinal);
            var ateBruto = fimBruto < 0 ? texto.Length : fimBruto + 3;
            saida.Append(texto, inicio, ateBruto - inicio);
            return ateBruto;
        }

        var verbatim = inicio > 0 && (texto[inicio - 1] == '@' || (inicio > 1 && texto[inicio - 1] == '$' && texto[inicio - 2] == '@'));
        var i = inicio + 1;
        while (i < texto.Length)
        {
            if (!verbatim && texto[i] == '\\')
            {
                i += 2;
                continue;
            }

            if (texto[i] == '"')
            {
                if (verbatim && i + 1 < texto.Length && texto[i + 1] == '"')
                {
                    i += 2;
                    continue;
                }

                i++;
                break;
            }

            if (!verbatim && texto[i] == '\n')
            {
                break;   // texto comum não atravessa linha: aspa solta (markup do Razor) não engole o resto do arquivo
            }

            i++;
        }

        var ate = Math.Min(i, texto.Length);
        saida.Append(texto, inicio, ate - inicio);
        return ate;
    }

    /// <summary>O número da linha (a partir de 1) de uma posição do texto.</summary>
    public static int Linha(string texto, int posicao) => texto.AsSpan(0, posicao).Count('\n') + 1;
}
