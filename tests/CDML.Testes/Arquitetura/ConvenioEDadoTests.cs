using System.Text.RegularExpressions;
using FluentAssertions;

namespace CDML.Testes.Arquitetura;

/// <summary>
/// Função de aptidão: convênio é dado, não código (CLAUDE.md, DX 2). Nenhum nome de operadora aparece no código de
/// <c>src/</c> (fora de comentário): regra de operadora, formato de guia, prazo e preço são cadastro. Um
/// <c>if (convenio.Nome == "...")</c> é a regra de UMA clínica escrita no código, que é o que o CDML não faz (CLAUDE.md, "O que é
/// o projeto"). Bancos (extrato, PIX) não entram aqui: só operadoras de plano de saúde.
/// </summary>
public partial class ConvenioEDadoTests
{
    /// <summary>"src/arquivo" que pode citar uma operadora fora de comentário, com o motivo. Hoje vazia.</summary>
    private static readonly Dictionary<string, string> Excecoes = new(StringComparer.Ordinal)
    {
    };

    /// <summary>Operadoras comuns no Brasil. "Bradesco" e "Porto Seguro" só com "Saúde" (sozinhos são banco e seguradora).</summary>
    [GeneratedRegex(@"\b(unimed|amil|bradesco\s*sa[uú]de|sul\s*am[eé]rica|hapvida|notre\s*dame|interm[eé]dica|cassi|geap|petrobras|" +
                    @"postal\s*sa[uú]de|golden\s*cross|porto\s*seguro\s*sa[uú]de|prevent\s*senior|care\s*plus|mediservice|omint|" +
                    @"sa[uú]de\s*caixa|fusex|ipasgo|iamspe|planserv|camed|allianz\s*sa[uú]de)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex NomeDeOperadora();

    [Fact]
    public void Nenhum_nome_de_operadora_decide_fluxo_no_codigo()
    {
        var achados = new List<string>();
        foreach (var projeto in new[] { "CDML.Dominio", "CDML.Aplicacao", "CDML.Infraestrutura", "CDML.Integracoes", "CDML.Web" })
        {
            foreach (var (relativo, completo) in FontesDoRepositorio.Fontes(projeto, ".cs", ".razor"))
            {
                if (Excecoes.ContainsKey(relativo)) continue;
                var codigo = FontesDoRepositorio.SemComentarios(File.ReadAllText(completo));
                achados.AddRange(NomeDeOperadora().Matches(codigo).Select(m => $"{relativo}:{FontesDoRepositorio.Linha(codigo, m.Index)} {m.Value}"));
            }
        }

        achados.Should().BeEmpty(
            "o que muda de uma operadora para outra é campo do cadastro do convênio (prazo, formato de guia, regra de glosa), lido " +
            "pela regra; nenhum nome de operadora decide fluxo no código (CLAUDE.md, DX 2). Dado fictício de teste fica em tests/; " +
            "se o nome é só texto de exemplo e não decide nada, ponha o arquivo em ConvenioEDadoTests.Excecoes com o motivo");
    }

    [Fact]
    public void A_regra_pega_a_operadora_e_deixa_o_banco()
    {
        NomeDeOperadora().IsMatch("if (convenio.Nome == \"UNIMED\") prazo = 30;").Should().BeTrue();
        NomeDeOperadora().IsMatch("var nome = \"Bradesco Saúde\";").Should().BeTrue();
        NomeDeOperadora().IsMatch("var banco = \"Bradesco\"; // código 237").Should().BeFalse("banco do extrato não é operadora");
        NomeDeOperadora().IsMatch("var familia = \"Amilton\";").Should().BeFalse("palavra inteira, não pedaço de nome");
    }
}
