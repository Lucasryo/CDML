using System.Reflection;
using System.Text.RegularExpressions;
using FluentAssertions;

namespace CDML.Testes.Arquitetura;

/// <summary>
/// Função de aptidão: dinheiro é <c>decimal</c> (CLAUDE.md, DX 3). Nenhuma propriedade, campo, parâmetro ou retorno com nome de
/// dinheiro é <c>double</c>, <c>float</c> ou <c>Half</c> no Domínio e na Aplicação: ponto flutuante não soma centavos certo
/// (0,1 + 0,2 ≠ 0,3) e o arredondamento tem regra escrita (docs/decisoes/financeiro-arredondamento.md).
/// </summary>
public partial class DinheiroEmDecimalTests
{
    /// <summary>
    /// Palavras de dinheiro no nome do membro. Ponto flutuante é permitido no que não é dinheiro (nota de semelhança da busca,
    /// posição de texto no PDF, medida clínica): esses nomes não casam aqui. Se casar e não for dinheiro, vai para a
    /// <see cref="Excecoes"/> com o motivo.
    /// </summary>
    [GeneratedRegex(@"Valor|Preco|Total|Saldo|Juros|Multa|Desconto|Repasse|Custo|Tarifa|Honorario|Glosa|Pago|Recebid|Receita|Despesa|" +
                    @"Credito|Debito|Troco|Dinheiro|Moeda|Montante|Quantia|Acrescimo|Encargo|Parcela|Faturad|Liquido|Bruto|Imposto|Comissao|Reembolso",
        RegexOptions.IgnoreCase)]
    private static partial Regex NomeDeDinheiro();

    /// <summary>"Tipo.Membro" que casa com o nome de dinheiro sem ser dinheiro, com o motivo. A lista só diminui.</summary>
    private static readonly Dictionary<string, string> Excecoes = new(StringComparer.Ordinal)
    {
    };

    [Fact]
    public void Nenhum_valor_de_dinheiro_e_ponto_flutuante_no_dominio_nem_na_aplicacao()
    {
        var achados = new List<string>();
        foreach (var assembly in new[] { typeof(CDML.Dominio.Financeiro.Titulo).Assembly, typeof(CDML.Aplicacao.Portas.IRelogio).Assembly })
        {
            foreach (var tipo in Tipos(assembly))
            {
                const BindingFlags todos = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                foreach (var p in tipo.GetProperties(todos)) Conferir(tipo, p.Name, p.PropertyType, achados);
                foreach (var f in tipo.GetFields(todos)) Conferir(tipo, f.Name, f.FieldType, achados);
                foreach (var m in tipo.GetMethods(todos).Cast<MethodBase>().Concat(tipo.GetConstructors(todos)))
                {
                    if (m is MethodInfo mi && !mi.IsSpecialName) Conferir(tipo, m.Name, mi.ReturnType, achados);
                    foreach (var parametro in m.GetParameters()) Conferir(tipo, $"{m.Name}({parametro.Name})", parametro.ParameterType, achados, parametro.Name);
                }
            }
        }

        achados.Should().BeEmpty(
            "dinheiro é decimal com duas casas, nunca ponto flutuante (CLAUDE.md, DX 3). Troque o tipo para decimal (ou decimal?); " +
            "se o nome casou por acaso e o número não é dinheiro (percentual de semelhança, coordenada, medida clínica), renomeie " +
            "ou ponha \"Tipo.Membro\" em DinheiroEmDecimalTests.Excecoes com o motivo");
    }

    private static void Conferir(Type tipo, string membro, Type tipoDoValor, List<string> achados, string? nomeParaConferir = null)
    {
        var nome = nomeParaConferir ?? membro;
        if (nome.Contains('<', StringComparison.Ordinal) || !PontoFlutuante(tipoDoValor) || !NomeDeDinheiro().IsMatch(nome))
        {
            return;
        }

        var chave = $"{tipo.Name}.{membro}";
        if (!Excecoes.ContainsKey(chave))
        {
            achados.Add($"{tipo.FullName}.{membro}: {tipoDoValor.Name}");
        }
    }

    /// <summary>
    /// Ponto flutuante, também embrulhado: <c>double?</c>, <c>float[]</c>, <c>List&lt;double&gt;</c>,
    /// <c>IReadOnlyDictionary&lt;Guid, float&gt;</c>, <c>Task&lt;double&gt;</c> (os genéricos escapavam: revisão do PR #24).
    /// </summary>
    private static bool PontoFlutuante(Type t)
    {
        if (t.IsByRef || t.IsArray || t.IsPointer)
        {
            return PontoFlutuante(t.GetElementType()!);
        }

        if (t.IsGenericType)
        {
            return t.GetGenericArguments().Any(a => !a.IsGenericParameter && PontoFlutuante(a));
        }

        return t == typeof(double) || t == typeof(float) || t == typeof(Half);
    }

    private static IEnumerable<Type> Tipos(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            return e.Types.Where(t => t is not null)!;
        }
    }

    [Fact]
    public void A_heuristica_pega_o_que_e_dinheiro_e_deixa_o_resto()
    {
        // A prova do contrário: o teste de cima não passa por estar cego.
        var achados = new List<string>();
        Conferir(typeof(DinheiroEmDecimalTests), "ValorTotal", typeof(double), achados);
        Conferir(typeof(DinheiroEmDecimalTests), "SaldoDaConta", typeof(float?), achados);
        Conferir(typeof(DinheiroEmDecimalTests), "Semelhanca", typeof(double), achados);
        Conferir(typeof(DinheiroEmDecimalTests), "Esquerda", typeof(double), achados);
        Conferir(typeof(DinheiroEmDecimalTests), "Valor", typeof(decimal), achados);
        Conferir(typeof(DinheiroEmDecimalTests), "ValoresDasParcelas", typeof(List<double>), achados);
        Conferir(typeof(DinheiroEmDecimalTests), "SaldosPorConta", typeof(IReadOnlyDictionary<Guid, float>), achados);
        Conferir(typeof(DinheiroEmDecimalTests), "TotalAsync", typeof(Task<IReadOnlyList<double?>>), achados);
        Conferir(typeof(DinheiroEmDecimalTests), "ValoresDasParcelas", typeof(List<decimal>), achados);

        achados.Should().HaveCount(5, "double e float? diretos e três embrulhados em genérico; decimal em lista passa");
    }
}
