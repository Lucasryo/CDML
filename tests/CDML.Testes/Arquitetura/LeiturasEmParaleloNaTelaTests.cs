using System.Text.RegularExpressions;
using FluentAssertions;

namespace CDML.Testes.Arquitetura;

/// <summary>
/// Função de aptidão da lição do DbContext (CLAUDE.md, "Lições de um projeto anterior"; docs/agentes/licoes.md): nas telas
/// (Blazor no servidor) nada de <c>Task.WhenAll</c>, <c>Parallel.*</c> nem <c>AsParallel</c>. O DbContext não aceita duas
/// leituras ao mesmo tempo, e cada leitura paralela de escopo abre uma conexão (v96: 28 conexões no mesmo segundo ao abrir uma
/// tela). As telas leem uma depois da outra e mostram cada parte quando chega; o teto por circuito é o
/// <c>Ligacoes/LimiteDeLeituras</c>.
/// </summary>
public partial class LeiturasEmParaleloNaTelaTests
{
    /// <summary>"src/arquivo" da Web que pode rodar em paralelo, com o motivo (não toca banco). Hoje vazia.</summary>
    private static readonly Dictionary<string, string> Excecoes = new(StringComparer.Ordinal)
    {
    };

    [GeneratedRegex(@"\bTask\s*\.\s*WhenAll\b|\bParallel\s*\.\s*For(Each)?(Async)?\b|\.\s*AsParallel\s*\(")]
    private static partial Regex EmParalelo();

    [Fact]
    public void Nenhuma_tela_le_em_paralelo()
    {
        var achados = new List<string>();
        foreach (var (relativo, completo) in FontesDoRepositorio.Fontes("CDML.Web", ".cs", ".razor"))
        {
            if (Excecoes.ContainsKey(relativo)) continue;
            var codigo = FontesDoRepositorio.SemComentarios(File.ReadAllText(completo));
            achados.AddRange(EmParalelo().Matches(codigo).Select(m => $"{relativo}:{FontesDoRepositorio.Linha(codigo, m.Index)} {m.Value}"));
        }

        achados.Should().BeEmpty(
            "no Blazor Server as leituras vão uma depois da outra (await a; await b), cada parte aparecendo quando chega. Se o " +
            "paralelo não toca banco (só CPU ou arquivo), ponha o arquivo em LeiturasEmParaleloNaTelaTests.Excecoes com o motivo");
    }

    [Fact]
    public void A_regra_pega_o_paralelo_e_ignora_o_comentario()
    {
        var codigo = FontesDoRepositorio.SemComentarios(
            "await Task.WhenAll(a, b);\n// nada de Task.WhenAll\n@* Task.WhenAll *@\nParallel.ForEach(x, f);\nvar l = lista.AsParallel();\n/* Task.WhenAll */");
        EmParalelo().Matches(codigo).Should().HaveCount(3, "três usos reais; os três comentários não contam");
    }
}
