using System.Globalization;
using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Consultorio;

/// <summary>O que aconteceu com a região entre duas datas do mapa do corpo.</summary>
public enum MudancaNoCorpo
{
    /// <summary>Marcada na data mais nova e não na mais antiga.</summary>
    Apareceu = 1,

    /// <summary>Marcada na data mais antiga e não na mais nova.</summary>
    Sumiu = 2,

    /// <summary>Marcada nas duas.</summary>
    Continua = 3,
}

/// <summary>
/// Um ponto da linha do tempo do mapa: um atendimento com as regiões como ficaram nele (o último registro de cada uma, o adendo
/// mais novo ou o assinado). <paramref name="Atual"/>: o atendimento aberto na tela.
/// </summary>
public sealed record DiaDoCorpo(Guid AtendimentoId, DateTimeOffset Em, DateOnly Dia, bool Atual, IReadOnlyList<AchadoPorRegiaoNaTela> Achados)
{
    /// <summary>Tem região avaliada (qualquer estado): é o que faz o dia entrar na comparação.</summary>
    public bool TemAvaliacao => Achados.Count > 0;
}

/// <summary>
/// Uma região na comparação. <paramref name="AvaliadaDepois"/> separa o "resolvido" (o médico avaliou de novo e registrou sem
/// alteração) do "sem registro" (a região não foi avaliada na data mais nova): o sistema não conclui o que ninguém escreveu.
/// </summary>
public sealed record RegiaoComparada(string Regiao, string Nome, int Ordem, MudancaNoCorpo Mudanca, EstadoDaRegiao? Antes, EstadoDaRegiao? Depois, LadoDoCorpo? Lado,
    bool AvaliadaDepois);

/// <summary>A comparação de duas datas, da mais antiga para a mais nova, com as regiões na ordem do corpo.</summary>
public sealed record ComparacaoDoCorpo(DiaDoCorpo Antes, DiaDoCorpo Depois, IReadOnlyList<RegiaoComparada> Regioes)
{
    public int Quantas(MudancaNoCorpo m) => Regioes.Count(r => r.Mudanca == m);

    /// <summary>Sumiram porque o médico reavaliou e registrou sem alteração.</summary>
    public int Resolvidas => Regioes.Count(r => r.Mudanca == MudancaNoCorpo.Sumiu && r.AvaliadaDepois);

    /// <summary>Estavam marcadas e não foram avaliadas na data mais nova: não é melhora, é falta de registro.</summary>
    public int SemRegistro => Regioes.Count(r => r.Mudanca == MudancaNoCorpo.Sumiu && !r.AvaliadaDepois);
}

/// <summary>
/// "O corpo no tempo" (v111): a linha do tempo das marcações do mapa do corpo e a comparação de duas datas. Regra pura, sem
/// banco: os dias vêm do que o consultório já lê (o atendimento na tela e <see cref="MapaDoPaciente.Evolucoes"/>, só para quem
/// lê o prontuário). Marcada é a região que o médico deixou em "acompanhar" ou "alterado"; "sem alteração" não é marcação.
/// Só descreve o que foi registrado: não sugere diagnóstico nem conduta.
/// </summary>
public static class CorpoNoTempo
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// A linha do tempo, da data mais antiga para a mais nova: cada evolução antiga com exame por região e o atendimento da tela
    /// (sempre, para dar a volta ao de hoje; sem avaliação, ele não entra na comparação).
    /// </summary>
    public static IReadOnlyList<DiaDoCorpo> Dias(IEnumerable<EvolucaoNoMapa> evolucoes, Guid atualId, DateTimeOffset atualEm, IEnumerable<AchadoPorRegiaoNaTela> achadosDoAtual)
    {
        ArgumentNullException.ThrowIfNull(evolucoes);
        ArgumentNullException.ThrowIfNull(achadosDoAtual);
        var dias = evolucoes.Where(e => e.AtendimentoId != atualId && e.Achados.Count > 0)
            .Select(e => new DiaDoCorpo(e.AtendimentoId, e.Em, MapaDoPacienteMontado.DiaNaClinica(e.Em), false, UltimosDe(e.Achados)))
            .Append(new DiaDoCorpo(atualId, atualEm, MapaDoPacienteMontado.DiaNaClinica(atualEm), true, UltimosDe(achadosDoAtual)));
        return dias.OrderBy(d => d.Em).ThenBy(d => d.Atual).ToList();
    }

    /// <summary>O controle só aparece com alguma data anterior (ou posterior) à do atendimento da tela.</summary>
    public static bool TemOutrasDatas(IReadOnlyList<DiaDoCorpo> dias) => dias.Any(d => !d.Atual);

    /// <summary>Os dias que entram na comparação: os que têm região avaliada. Comparar pede dois.</summary>
    public static IReadOnlyList<DiaDoCorpo> Comparaveis(IReadOnlyList<DiaDoCorpo> dias) => dias.Where(d => d.TemAvaliacao).ToList();

    /// <summary>As regiões marcadas no dia: o último registro de cada uma está em "acompanhar" ou "alterado".</summary>
    public static IReadOnlySet<string> Marcadas(IEnumerable<AchadoPorRegiaoNaTela> achados) =>
        UltimosDe(achados).Where(a => Marcada(a.Estado)).Select(a => a.Regiao).ToHashSet(StringComparer.Ordinal);

    private static bool Marcada(EstadoDaRegiao estado) => estado is EstadoDaRegiao.Acompanhar or EstadoDaRegiao.Alterado;

    /// <summary>
    /// A regra, em conjuntos: o que está só no depois apareceu; só no antes, sumiu; nos dois, continua. O que não está em nenhum
    /// não entra.
    /// </summary>
    public static IReadOnlyDictionary<string, MudancaNoCorpo> Comparar(IReadOnlySet<string> antes, IReadOnlySet<string> depois)
    {
        ArgumentNullException.ThrowIfNull(antes);
        ArgumentNullException.ThrowIfNull(depois);
        var mudancas = new Dictionary<string, MudancaNoCorpo>(StringComparer.Ordinal);
        foreach (var r in depois) mudancas[r] = antes.Contains(r) ? MudancaNoCorpo.Continua : MudancaNoCorpo.Apareceu;
        foreach (var r in antes.Where(r => !depois.Contains(r))) mudancas[r] = MudancaNoCorpo.Sumiu;
        return mudancas;
    }

    /// <summary>Compara dois dias. A ordem de quem chama não importa: o mais antigo é sempre o "antes".</summary>
    public static ComparacaoDoCorpo Comparar(DiaDoCorpo um, DiaDoCorpo outro)
    {
        ArgumentNullException.ThrowIfNull(um);
        ArgumentNullException.ThrowIfNull(outro);
        var (antes, depois) = outro.Em < um.Em || (outro.Em == um.Em && um.Atual) ? (outro, um) : (um, outro);
        var eraAssim = antes.Achados.ToDictionary(a => a.Regiao, StringComparer.Ordinal);
        var ficouAssim = depois.Achados.ToDictionary(a => a.Regiao, StringComparer.Ordinal);
        var regioes = Comparar(Marcadas(antes.Achados), Marcadas(depois.Achados)).Select(par =>
        {
            var a = eraAssim.GetValueOrDefault(par.Key);
            var d = ficouAssim.GetValueOrDefault(par.Key);
            var visto = d ?? a!;
            return new RegiaoComparada(par.Key, visto.Nome, visto.Ordem, par.Value, a?.Estado, d?.Estado, (d is not null && Marcada(d.Estado) ? d : a ?? d)?.Lado, d is not null);
        });
        return new ComparacaoDoCorpo(antes, depois, regioes.OrderBy(r => r.Ordem).ThenBy(r => r.Regiao, StringComparer.Ordinal).ToList());
    }

    /// <summary>O estado da região em palavras, o mesmo no selo e no leitor de tela ("Novo", "Resolvido", "Sem registro", "Continua").</summary>
    public static string Rotulo(RegiaoComparada r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return r.Mudanca switch
        {
            MudancaNoCorpo.Apareceu => "Novo",
            MudancaNoCorpo.Continua => "Continua",
            _ => r.AvaliadaDepois ? "Resolvido" : "Sem registro",
        };
    }

    /// <summary>A linha da lista: "Novo desde 03/11: Pulmões (direito)"; "Resolvido: Carótidas"; "Sem registro em 12/11: Fígado".</summary>
    public static string Frase(RegiaoComparada r, ComparacaoDoCorpo c)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(c);
        var nome = r.Lado is { } lado ? $"{r.Nome} ({RegioesDoCorpo.Rotulo(lado).ToLowerInvariant()})" : r.Nome;
        return r.Mudanca switch
        {
            MudancaNoCorpo.Apareceu => $"Novo desde {DataCurta(c.Antes.Dia, c.Depois.Dia)}: {nome}",
            MudancaNoCorpo.Continua => $"Continua: {nome}",
            _ => r.AvaliadaDepois ? $"Resolvido: {nome}" : $"Sem registro em {DataCurta(c.Depois.Dia, c.Antes.Dia)}: {nome}",
        };
    }

    /// <summary>"03/11", com o ano quando as duas datas são de anos diferentes.</summary>
    public static string DataCurta(DateOnly dia, DateOnly outra) => dia.ToString(dia.Year == outra.Year ? "dd/MM" : "dd/MM/yyyy", PtBr);

    /// <summary>
    /// Como cada região ficou no atendimento: o último registro dela (o adendo mais novo, ou o assinado), na ordem do corpo. É o
    /// que o mapa de uma data antiga pinta e o que a comparação usa: os dois sempre dizem a mesma coisa.
    /// </summary>
    public static IReadOnlyList<AchadoPorRegiaoNaTela> UltimoDeCadaRegiao(IEnumerable<AchadoPorRegiaoNaTela> achados)
    {
        ArgumentNullException.ThrowIfNull(achados);
        return UltimosDe(achados);
    }

    private static List<AchadoPorRegiaoNaTela> UltimosDe(IEnumerable<AchadoPorRegiaoNaTela> achados) =>
        achados.GroupBy(a => a.Regiao, StringComparer.Ordinal).Select(g => g.OrderBy(a => a.Em).ThenBy(a => a.Adendo).Last()).OrderBy(a => a.Ordem).ToList();
}
