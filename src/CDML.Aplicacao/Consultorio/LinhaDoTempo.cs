namespace CDML.Aplicacao.Consultorio;

/// <summary>Os grupos do filtro "tipo" da linha do tempo: o que o médico procura, não o nome da tabela.</summary>
public enum GrupoDaLinhaDoTempo
{
    Consultas = 1,
    Evolucoes = 2,
    Documentos = 3,
    Arquivos = 4,
    Procedimentos = 5,
    MapaDoCorpo = 6,
    Faltas = 7,
}

/// <summary>O período do filtro da linha do tempo.</summary>
public enum PeriodoDaLinhaDoTempo
{
    Tudo = 0,
    UltimosTrintaDias = 1,
    UltimosSeisMeses = 2,
    UltimoAno = 3,
}

/// <summary>
/// A linha do tempo única do paciente (dono, 22/11/2026): os itens do histórico (IServicoDoConsultorio.HistoricoAsync, uma fonte só)
/// num fio cronológico, com filtro por tipo, profissional e período. Sem banco: a tela da prévia e a real filtram igual.
/// </summary>
public static class RegrasDaLinhaDoTempo
{
    public static GrupoDaLinhaDoTempo Grupo(TipoNoHistorico tipo) => tipo switch
    {
        TipoNoHistorico.Atendimento => GrupoDaLinhaDoTempo.Consultas,
        TipoNoHistorico.Evolucao or TipoNoHistorico.Adendo or TipoNoHistorico.Ficha => GrupoDaLinhaDoTempo.Evolucoes,
        TipoNoHistorico.Anexo => GrupoDaLinhaDoTempo.Arquivos,
        TipoNoHistorico.ProcedimentoNaSala => GrupoDaLinhaDoTempo.Procedimentos,
        TipoNoHistorico.AvaliacaoNoMapa => GrupoDaLinhaDoTempo.MapaDoCorpo,
        TipoNoHistorico.Falta => GrupoDaLinhaDoTempo.Faltas,
        _ => GrupoDaLinhaDoTempo.Documentos,
    };

    public static string Rotulo(GrupoDaLinhaDoTempo g) => g switch
    {
        GrupoDaLinhaDoTempo.Consultas => "Consultas",
        GrupoDaLinhaDoTempo.Evolucoes => "Evoluções",
        GrupoDaLinhaDoTempo.Documentos => "Receitas, atestados e exames",
        GrupoDaLinhaDoTempo.Arquivos => "Arquivos",
        GrupoDaLinhaDoTempo.Procedimentos => "Procedimentos",
        GrupoDaLinhaDoTempo.MapaDoCorpo => "Mapa do corpo",
        _ => "Faltas",
    };

    public static string Rotulo(PeriodoDaLinhaDoTempo p) => p switch
    {
        PeriodoDaLinhaDoTempo.UltimosTrintaDias => "Últimos 30 dias",
        PeriodoDaLinhaDoTempo.UltimosSeisMeses => "Últimos 6 meses",
        PeriodoDaLinhaDoTempo.UltimoAno => "Último ano",
        _ => "Todo o período",
    };

    /// <summary>O primeiro dia que entra no período (nulo: todo o período).</summary>
    public static DateOnly? Inicio(PeriodoDaLinhaDoTempo p, DateOnly hoje) => p switch
    {
        PeriodoDaLinhaDoTempo.UltimosTrintaDias => hoje.AddDays(-30),
        PeriodoDaLinhaDoTempo.UltimosSeisMeses => hoje.AddMonths(-6),
        PeriodoDaLinhaDoTempo.UltimoAno => hoje.AddYears(-1),
        _ => null,
    };

    /// <summary>Do mais novo ao mais antigo, com os filtros (nulo é "todos").</summary>
    public static IReadOnlyList<ItemDoHistorico> Filtrar(IEnumerable<ItemDoHistorico> itens, GrupoDaLinhaDoTempo? grupo, string? profissional,
        PeriodoDaLinhaDoTempo periodo, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(itens);
        var inicio = Inicio(periodo, hoje);
        return itens
            .Where(i => grupo is null || Grupo(i.Tipo) == grupo)
            .Where(i => string.IsNullOrWhiteSpace(profissional) || string.Equals(i.Autor, profissional, StringComparison.Ordinal))
            .Where(i => inicio is null || DateOnly.FromDateTime(i.Em.ToOffset(TimeSpan.FromHours(-3)).DateTime) >= inicio)
            .OrderByDescending(i => i.Em).ToList();
    }

    /// <summary>Os profissionais que aparecem no histórico (as opções do filtro), em ordem de nome.</summary>
    public static IReadOnlyList<string> Profissionais(IEnumerable<ItemDoHistorico> itens) =>
        itens.Select(i => i.Autor).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.Ordinal)
            .OrderBy(a => a, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true)).ToList();
}
