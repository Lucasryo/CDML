using CDML.Dominio.Faturamento;
using CDML.Web.Design;

namespace CDML.Web.Telas.Configuracao;

/// <summary>
/// Conselho e UF do profissional se escolhem, não se digitam: as duas siglas vão na guia TISS como código (tabelas 26 e 59),
/// e uma letra trocada só aparecia na recusa da guia. As siglas aceitas vêm de <see cref="TabelasTiss"/> (um lugar só);
/// aqui fica o nome que ajuda a achar ("rio" acha RJ e RN, "fisio" acha CREFITO).
/// Valor antigo fora da tabela continua aparecendo, marcado, para a pessoa ver o que estava gravado e trocar.
/// </summary>
public static class EscolhasDoConselho
{
    private static readonly IReadOnlyDictionary<string, string> NomesDosConselhos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["CRM"] = "Medicina", ["CRP"] = "Psicologia", ["CREFITO"] = "Fisioterapia e terapia ocupacional", ["CREFONO"] = "Fonoaudiologia",
        ["CRN"] = "Nutrição", ["COREN"] = "Enfermagem", ["CRO"] = "Odontologia", ["CRBM"] = "Biomedicina", ["CRF"] = "Farmácia",
        ["CREF"] = "Educação física", ["CRESS"] = "Serviço social", ["CRBIO"] = "Biologia", ["CRMV"] = "Medicina veterinária",
        ["CRTR"] = "Técnicos em radiologia", ["OUTROS"] = "Outro conselho",
    };

    private static readonly IReadOnlyDictionary<string, string> NomesDasUfs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["AC"] = "Acre", ["AL"] = "Alagoas", ["AP"] = "Amapá", ["AM"] = "Amazonas", ["BA"] = "Bahia", ["CE"] = "Ceará",
        ["DF"] = "Distrito Federal", ["ES"] = "Espírito Santo", ["GO"] = "Goiás", ["MA"] = "Maranhão", ["MT"] = "Mato Grosso",
        ["MS"] = "Mato Grosso do Sul", ["MG"] = "Minas Gerais", ["PA"] = "Pará", ["PB"] = "Paraíba", ["PR"] = "Paraná",
        ["PE"] = "Pernambuco", ["PI"] = "Piauí", ["RJ"] = "Rio de Janeiro", ["RN"] = "Rio Grande do Norte",
        ["RS"] = "Rio Grande do Sul", ["RO"] = "Rondônia", ["RR"] = "Roraima", ["SC"] = "Santa Catarina", ["SP"] = "São Paulo",
        ["SE"] = "Sergipe", ["TO"] = "Tocantins",
    };

    /// <summary>Os conselhos da tabela 26, os mais comuns na clínica primeiro e "OUTROS" no fim.</summary>
    public static IReadOnlyList<OpcaoDeEscolha> Conselhos(string? atual)
    {
        var siglas = NomesDosConselhos.Keys.Where(TabelasTiss.Conselhos.ContainsKey)
            .Concat(TabelasTiss.Conselhos.Keys.Where(k => !NomesDosConselhos.ContainsKey(k)).Order(StringComparer.Ordinal));
        return ComOAtual(siglas.Select(s => new OpcaoDeEscolha(s, s, NomesDosConselhos.GetValueOrDefault(s))).ToList(), atual);
    }

    /// <summary>As 27 UFs da tabela 59, em ordem da sigla.</summary>
    public static IReadOnlyList<OpcaoDeEscolha> Ufs(string? atual) =>
        ComOAtual(TabelasTiss.Ufs.Keys.Order(StringComparer.Ordinal).Select(s => new OpcaoDeEscolha(s, s, NomesDasUfs.GetValueOrDefault(s))).ToList(), atual);

    private static List<OpcaoDeEscolha> ComOAtual(List<OpcaoDeEscolha> opcoes, string? atual)
    {
        if (!string.IsNullOrWhiteSpace(atual) && !opcoes.Any(o => string.Equals(o.Valor, atual, StringComparison.OrdinalIgnoreCase)))
            opcoes.Insert(0, new OpcaoDeEscolha(atual, atual, "fora da tabela do TISS: escolha outro"));
        return opcoes;
    }
}
