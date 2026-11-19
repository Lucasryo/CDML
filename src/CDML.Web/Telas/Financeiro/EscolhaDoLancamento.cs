using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Telas.Financeiro;

/// <summary>
/// As opções das escolhas do lançamento (quem paga, quem deve, categoria, centro): os recentes no topo e o resto agrupado
/// pelo tipo, na ordem que faz sentido para a tela. Fica fora da tela para ter teste.
/// </summary>
public static class EscolhaDoLancamento
{
    /// <summary>Quantos recentes aparecem no topo do pop-out.</summary>
    public const int Recentes = 5;

    public const string GrupoDosRecentes = "Usados por último";

    /// <summary>A ordem dos grupos em Contas a pagar: quem costuma receber da clínica vem primeiro.</summary>
    public static readonly IReadOnlyList<TipoDeCadastro> OrdemParaPagar =
        [TipoDeCadastro.Fornecedor, TipoDeCadastro.Profissional, TipoDeCadastro.Outro, TipoDeCadastro.Convenio, TipoDeCadastro.Paciente];

    /// <summary>A ordem dos grupos em Contas a receber: quem costuma pagar a clínica vem primeiro.</summary>
    public static readonly IReadOnlyList<TipoDeCadastro> OrdemParaReceber =
        [TipoDeCadastro.Paciente, TipoDeCadastro.Convenio, TipoDeCadastro.Outro, TipoDeCadastro.Fornecedor, TipoDeCadastro.Profissional];

    public static string Grupo(TipoDeCadastro tipo) => tipo switch
    {
        TipoDeCadastro.Paciente => "Pacientes",
        TipoDeCadastro.Convenio => "Convênios",
        TipoDeCadastro.Fornecedor => "Fornecedores",
        TipoDeCadastro.Profissional => "Profissionais",
        _ => "Outros"
    };

    public static string Nome(TipoDeCadastro tipo) => tipo switch
    {
        TipoDeCadastro.Paciente => "Paciente",
        TipoDeCadastro.Convenio => "Convênio",
        TipoDeCadastro.Fornecedor => "Fornecedor",
        TipoDeCadastro.Profissional => "Profissional",
        _ => "Outro"
    };

    /// <summary>
    /// Quem paga ou quem deve: só cadastros ativos; os <paramref name="recentes"/> (na ordem dada, até <see cref="Recentes"/>) no
    /// grupo do topo, com o tipo no selo, sem repetir abaixo; o resto por tipo, na <paramref name="ordem"/>, por nome. O apoio é
    /// o CPF ou CNPJ, para separar homônimos sem abrir outra tela.
    /// </summary>
    public static IReadOnlyList<OpcaoDeEscolha> Contrapartes(IEnumerable<Contraparte> cadastros, IReadOnlyList<Guid> recentes, IReadOnlyList<TipoDeCadastro> ordem)
    {
        ArgumentNullException.ThrowIfNull(cadastros);
        ArgumentNullException.ThrowIfNull(recentes);
        ArgumentNullException.ThrowIfNull(ordem);
        var ativos = cadastros.Where(c => c.Ativa).ToList();
        var porId = ativos.ToDictionary(c => c.Id);
        var topo = recentes.Distinct().Where(porId.ContainsKey).Take(Recentes).Select(id => porId[id]).ToList();
        var noTopo = topo.Select(c => c.Id).ToHashSet();
        var opcoes = topo.Select(c => new OpcaoDeEscolha(c.Id.ToString(), c.Nome, c.Documento, Nome(c.Tipo), GrupoDosRecentes)).ToList();
        var posicao = ordem.Select((t, i) => (t, i)).ToDictionary(x => x.t, x => x.i);
        opcoes.AddRange(ativos.Where(c => !noTopo.Contains(c.Id))
            .OrderBy(c => posicao.TryGetValue(c.Tipo, out var p) ? p : ordem.Count)
            .ThenBy(c => c.Nome, StringComparer.CurrentCultureIgnoreCase)
            .Select(c => new OpcaoDeEscolha(c.Id.ToString(), c.Nome, c.Documento, null, Grupo(c.Tipo))));
        return opcoes;
    }

    /// <summary>As categorias ativas do tipo, agrupadas pelo grupo do plano de contas, na ordem do plano.</summary>
    public static IReadOnlyList<OpcaoDeEscolha> Categorias(IEnumerable<Categoria> categorias, TipoDeCategoria tipo)
    {
        ArgumentNullException.ThrowIfNull(categorias);
        return categorias.Where(c => c.Ativa && c.Tipo == tipo)
            .Select(c => new OpcaoDeEscolha(c.Id.ToString(), c.Nome, null, null, string.IsNullOrWhiteSpace(c.Grupo) ? "Sem grupo" : c.Grupo)).ToList();
    }

    /// <summary>Os grupos do plano de contas do tipo (onde uma categoria nova pode entrar), sem repetir.</summary>
    public static IReadOnlyList<string> Grupos(IEnumerable<Categoria> categorias, TipoDeCategoria tipo)
    {
        ArgumentNullException.ThrowIfNull(categorias);
        return categorias.Where(c => c.Tipo == tipo && !string.IsNullOrWhiteSpace(c.Grupo)).Select(c => c.Grupo).Distinct().ToList();
    }

    /// <summary>Os centros de custo ativos.</summary>
    public static IReadOnlyList<OpcaoDeEscolha> Centros(IEnumerable<CentroDeCusto> centros)
    {
        ArgumentNullException.ThrowIfNull(centros);
        return centros.Where(c => c.Ativo).Select(c => new OpcaoDeEscolha(c.Id.ToString(), c.Nome)).ToList();
    }
}
