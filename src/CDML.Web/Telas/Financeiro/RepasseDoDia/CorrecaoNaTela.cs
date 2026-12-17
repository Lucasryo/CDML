using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;

namespace CDML.Web.Telas.Financeiro;

/// <summary>
/// v121: onde cada correção do dia aparece na lista e quanto a linha dá com elas. Só forma: o valor de cada linha e de cada correção
/// vem do serviço.
/// </summary>
internal static class CorrecaoNaTela
{
    /// <summary>As linhas a fechar, cada correção logo depois da linha que ela corrige; a correção cuja linha não está mais aqui fica onde o serviço a pôs.</summary>
    public static IEnumerable<(LinhaDaProducao Linha, CorrecaoDoDia? Correcao)> EmOrdem(PreviaDoDia d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var porAjuste = d.Correcoes.ToDictionary(c => c.ChaveDoAjuste, StringComparer.Ordinal);
        var linhas = d.AFechar.ToDictionary(l => l.ChaveDeOrigem, StringComparer.Ordinal);
        foreach (var l in d.AFechar)
        {
            var correcao = porAjuste.GetValueOrDefault(l.ChaveDeOrigem);
            if (correcao is not null && linhas.ContainsKey(correcao.ChaveDaLinha)) continue;
            yield return (l, correcao);
            foreach (var c in d.Correcoes.Where(c => c.ChaveDaLinha == l.ChaveDeOrigem))
            {
                if (linhas.TryGetValue(c.ChaveDoAjuste, out var doAjuste)) yield return (doAjuste, c);
            }
        }
    }

    /// <summary>O que a linha dá hoje: o valor calculado mais as correções dela ainda a fechar (é o "valor visto" do pedido).</summary>
    public static decimal Atual(PreviaDoDia d, LinhaDaProducao linha)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(linha);
        return linha.Valor + d.Correcoes.Where(c => c.ChaveDaLinha == linha.ChaveDeOrigem).Sum(c => c.Valor);
    }
}
