namespace CDML.Dominio.Faturamento;

/// <summary>Tipo de consulta (TUSS tabela 52).</summary>
public enum TipoDeConsulta
{
    Primeira = 1,
    Retorno = 2,
    PreNatal = 3,
    PorEncaminhamento = 4
}

/// <summary>Indicador de acidente (TUSS tabela 36). Padrão: não acidente.</summary>
public enum IndicacaoDeAcidente
{
    Trabalho = 0,
    Transito = 1,
    Outros = 2,
    NaoAcidente = 9
}

/// <summary>Regime de atendimento (TUSS tabela 76). Padrão: ambulatorial.</summary>
public enum RegimeDeAtendimento
{
    Ambulatorial = 1,
    Domiciliar = 2,
    Internacao = 3,
    ProntoSocorro = 4,
    Telessaude = 5
}

/// <summary>Caráter do atendimento (TUSS tabela 23), na SP/SADT. Padrão: eletivo.</summary>
public enum CaraterDoAtendimento
{
    Eletivo = 1,
    UrgenciaEmergencia = 2
}

/// <summary>Tipo de atendimento (TUSS tabela 50), na SP/SADT. "Exames" é 23 desde a 4.03 (o antigo 05 saiu).</summary>
public enum TipoDeAtendimento
{
    Remocao = 1,
    PequenaCirurgia = 2,
    OutrasTerapias = 3,
    Consulta = 4,
    Quimioterapia = 8,
    Radioterapia = 9,
    TerapiaRenalSubstitutiva = 10,
    PequenoAtendimento = 13,
    Exame = 23
}

/// <summary>
/// Tabelas TISS 4.03.00 que o núcleo confere (docs/faturamento/tiss.md, seção 2). A guia guarda a
/// sigla (como a pessoa conhece); o XML leva o código destas tabelas.
/// </summary>
public static class TabelasTiss
{
    public const string VersaoPadrao = "4.03.00";

    /// <summary>Maior valor que cabe no XML (decimal 10,2: oito inteiros e duas casas).</summary>
    public const decimal ValorMaximo = 99_999_999.99m;

    /// <summary>Tabela de referência do procedimento (TUSS tabela 87): 22 = procedimentos e eventos em saúde.</summary>
    public const string TabelaDeProcedimentos = "22";

    /// <summary>Conselho profissional (TUSS tabela 26): sigla → código.</summary>
    public static IReadOnlyDictionary<string, string> Conselhos { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["CRESS"] = "01", ["COREN"] = "02", ["CRF"] = "03", ["CREFONO"] = "04", ["CREFITO"] = "05", ["CRM"] = "06", ["CRN"] = "07",
        ["CRO"] = "08", ["CRP"] = "09", ["OUTROS"] = "10", ["CRBIO"] = "11", ["CRBM"] = "12", ["CREF"] = "13", ["CRMV"] = "14", ["CRTR"] = "15",
    };

    /// <summary>UF (TUSS tabela 59, códigos do IBGE): sigla → código. O XML recusa a sigla.</summary>
    public static IReadOnlyDictionary<string, string> Ufs { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["RO"] = "11", ["AC"] = "12", ["AM"] = "13", ["RR"] = "14", ["PA"] = "15", ["AP"] = "16", ["TO"] = "17",
        ["MA"] = "21", ["PI"] = "22", ["CE"] = "23", ["RN"] = "24", ["PB"] = "25", ["PE"] = "26", ["AL"] = "27", ["SE"] = "28", ["BA"] = "29",
        ["MG"] = "31", ["ES"] = "32", ["RJ"] = "33", ["SP"] = "35", ["PR"] = "41", ["SC"] = "42", ["RS"] = "43",
        ["MS"] = "50", ["MT"] = "51", ["GO"] = "52", ["DF"] = "53",
    };

    /// <summary>Tabelas de referência aceitas no item (TUSS tabela 87).</summary>
    public static IReadOnlySet<string> TabelasDeReferencia { get; } = new HashSet<string> { "00", "18", "19", "20", "22" };
}
