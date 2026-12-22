using System.Globalization;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Dominio.Analise;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Analise.Metas;

public enum IndicadorDaMeta
{
    Ocupacao = 1,
    Faltas = 2,
    Ticket = 3,
    Receita = 4,
}

public enum SituacaoDaMeta
{
    SemMeta = 0,
    SemDado = 1,
    Dentro = 2,
    Fora = 3,
}

/// <summary>
/// Os números de um período como o RDO os calcula (<see cref="CentralDeRelatorios"/>): nada aqui é conta nova. Nulo é "sem dado"
/// (sem horário ofertado, sem agendado, sem atendimento com valor), nunca zero.
/// </summary>
/// <param name="Receita">Na clínica, o Recebido do RDO (a mesma receita da meta do mês); no profissional, o Faturado dele.</param>
public sealed record NumerosDoRdo(decimal? Ocupacao, decimal? Faltas, decimal? Ticket, decimal? Receita, int Agendados, int FaltasContadas, int Ofertados, int Vagos)
{
    /// <summary>
    /// O mês entra nas médias quando teve movimento: alguém agendado ou receita. A grade sozinha (horário ofertado, nada marcado)
    /// não é dado: daria ocupação 0% e receita zero, e puxaria a média para baixo (v123, R3-12).
    /// </summary>
    public bool TemDado => Agendados > 0 || Receita is { } r && r != 0m;

    /// <summary>Lê os números do RDO pronto, pelos rótulos dele. Rótulo que sumiu é erro (o teste no banco pega), não "sem dado".</summary>
    public static NumerosDoRdo Do(RelatorioPronto rdo, bool daClinica)
    {
        ArgumentNullException.ThrowIfNull(rdo);
        return new NumerosDoRdo(Numero(rdo, "Ocupação"), DaTabela(rdo, "Movimento", "% falta"), Numero(rdo, "Ticket médio"), Numero(rdo, daClinica ? "Recebido" : "Faturado"),
            (int)(Numero(rdo, "Agendados") ?? 0m), (int)(Numero(rdo, "Faltas") ?? 0m), (int)(DaTabela(rdo, "Frequência e ocupação", "Horários ofertados") ?? 0m),
            (int)(DaTabela(rdo, "Frequência e ocupação", "Vagos") ?? 0m));
    }

    /// <summary>O número de topo do RDO (o do período pedido).</summary>
    public static decimal? Numero(RelatorioPronto rdo, string rotulo)
    {
        ArgumentNullException.ThrowIfNull(rdo);
        var n = rdo.Numeros.FirstOrDefault(x => x.Rotulo == rotulo) ?? throw new InvalidOperationException($"O RDO não trouxe o número \"{rotulo}\".");
        return Decimal(n.Valor);
    }

    /// <summary>A última coluna da linha (o Acumulado, ou o Mês): no período pedido até hoje, é o próprio período.</summary>
    public static decimal? DaTabela(RelatorioPronto rdo, string tabela, string linha)
    {
        ArgumentNullException.ThrowIfNull(rdo);
        var t = rdo.Tabelas.FirstOrDefault(x => x.Titulo == tabela) ?? throw new InvalidOperationException($"O RDO não trouxe a tabela \"{tabela}\".");
        var l = t.Linhas.FirstOrDefault(x => x.Count > 1 && x[0] as string == linha) ?? throw new InvalidOperationException($"O RDO não trouxe a linha \"{linha}\".");
        return Decimal(l[^1] is CelulaTipada c ? c.Valor : l[^1]);
    }

    private static decimal? Decimal(object? valor) => valor is null ? null : Convert.ToDecimal(valor, CultureInfo.InvariantCulture);
}

/// <summary>Uma linha da visão: o indicador hoje × a meta × o mês passado inteiro × a média dos 3 meses inteiros.</summary>
/// <param name="Atingido">O quanto da meta já foi alcançado, em % inteiro para baixo (a regra de <see cref="CalculoDaMeta.Percentual"/>);
/// nas faltas, não se aplica (é teto, não alvo).</param>
/// <param name="MesesNaMedia">Quantos dos 3 meses entraram na média (<see cref="RegrasDasMetasDaClinica.Media"/>).</param>
public sealed record LinhaDaMeta(IndicadorDaMeta Indicador, string Rotulo, TipoDaColuna Tipo, decimal? Atual, decimal? Meta, decimal? MesPassado, decimal? MediaDosTresMeses,
    SituacaoDaMeta Situacao, int? Atingido, string? Apoio, int MesesNaMedia = 0)
{
    /// <summary>O apoio da média, quando ela não é de 3 meses: "média de 1 mês com dado", "média de 2 meses com dado", "nenhum mês com dado".</summary>
    public string? ApoioDaMedia => MesesNaMedia switch
    {
        0 => "nenhum mês com dado",
        1 => "média de 1 mês com dado",
        < 3 => $"média de {MesesNaMedia} meses com dado",
        _ => null,
    };
}

/// <summary>A recomendação da vez: uma frase e, se houver o que fazer, a ação ao lado (o rótulo e o endereço da tela).</summary>
public sealed record RecomendacaoDaMeta(string Regra, string Frase, string? Acao = null, string? Href = null);

public sealed record LeituraDasMetas(IReadOnlyList<LinhaDaMeta> Linhas, string? Ritmo, decimal? ProjecaoDaReceita, RecomendacaoDaMeta Recomendacao);

/// <summary>
/// As regras da visão "Metas da clínica", num lugar só e sem banco: as linhas, o ritmo e UMA recomendação, a primeira regra que
/// vale, nesta ordem: faltas acima do teto; ocupação que caiu 10% ou mais contra o mês passado; ocupação abaixo da meta; receita
/// que, no ritmo, fecha abaixo de 90% da meta; ticket abaixo da meta. Regra simples e explicável: nada de modelo.
/// </summary>
public static class RegrasDasMetasDaClinica
{
    /// <summary>A queda da ocupação contra o mês passado que vira recomendação, em % (relativa).</summary>
    public const int QuedaQueAvisa = 10;

    /// <summary>Abaixo deste % da meta, o ritmo da receita vira recomendação.</summary>
    public const int RitmoQueAvisa = 90;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <param name="ofertadosDoMes">Os horários ofertados do mês inteiro (do RDO): o ritmo é pela oferta que já passou, não pelo dia do calendário.</param>
    /// <param name="profissional">O nome do profissional; nulo é a clínica.</param>
    public static LeituraDasMetas Montar(NumerosDoRdo atual, NumerosDoRdo? mesPassado, IReadOnlyList<NumerosDoRdo> tresMeses, ValoresDaMeta metas, int ofertadosDoMes,
        string? profissional, bool mesEncerrado = false)
    {
        ArgumentNullException.ThrowIfNull(atual);
        ArgumentNullException.ThrowIfNull(tresMeses);
        ArgumentNullException.ThrowIfNull(metas);
        var projecao = Projecao(atual, ofertadosDoMes, mesEncerrado);
        var linhas = new List<LinhaDaMeta>
        {
            Linha(IndicadorDaMeta.Ocupacao, "Ocupação da agenda", TipoDaColuna.Percentual, atual.Ocupacao, metas.OcupacaoMinima, mesPassado?.Ocupacao, Media(tresMeses, n => n.Ocupacao),
                atual.Ofertados == 0 ? "sem horário ofertado" : $"{atual.Agendados} de {Quantos(atual.Ofertados, "horário", "horários")}"),
            Linha(IndicadorDaMeta.Faltas, "Faltas", TipoDaColuna.Percentual, atual.Faltas, metas.FaltaMaxima, mesPassado?.Faltas, Media(tresMeses, n => n.Faltas),
                atual.Agendados == 0 ? "sem agendado" : $"{atual.FaltasContadas} de {Quantos(atual.Agendados, "agendado", "agendados")}", teto: true),
            Linha(IndicadorDaMeta.Ticket, "Ticket médio", TipoDaColuna.Dinheiro, atual.Ticket, metas.TicketMedio, mesPassado?.Ticket, Media(tresMeses, n => n.Ticket), null),
            Linha(IndicadorDaMeta.Receita, profissional is null ? "Receita (recebido)" : "Receita (produzido)", TipoDaColuna.Dinheiro, atual.Receita, metas.Receita, mesPassado?.Receita,
                Media(tresMeses, n => n.Receita), null),
        };
        return new LeituraDasMetas(linhas, Ritmo(projecao, metas.Receita, mesEncerrado), projecao, Recomendar(atual, mesPassado, metas, projecao, profissional));
    }

    /// <summary>A receita no fim do mês, se o resto dos horários ofertados render como os que já passaram. Sem oferta passada, sem projeção.</summary>
    public static decimal? Projecao(NumerosDoRdo atual, int ofertadosDoMes, bool mesEncerrado = false)
    {
        ArgumentNullException.ThrowIfNull(atual);
        if (atual.Receita is not { } receita) return null;
        if (mesEncerrado) return receita;
        if (atual.Ofertados <= 0) return null;   // sem horário ofertado até hoje, não há ritmo para projetar
        return ofertadosDoMes <= atual.Ofertados ? receita : Math.Round(receita * ofertadosDoMes / atual.Ofertados, 2, MidpointRounding.AwayFromZero);
    }

    public static string? Ritmo(decimal? projecao, decimal? metaDeReceita, bool mesEncerrado = false)
    {
        if (projecao is not { } p) return null;
        if (metaDeReceita is not { } meta || meta <= 0m)
        {
            return mesEncerrado ? $"O mês fechou em {Dinheiro.Formatar(p)}." : $"No ritmo atual, a receita fecha o mês em {Dinheiro.Formatar(p)}.";
        }

        var pct = CalculoDaMeta.Percentual(p, meta);
        return mesEncerrado ? $"O mês fechou em {pct}% da meta ({Dinheiro.Formatar(p)})." : $"No ritmo atual, fecha o mês em {pct}% da meta ({Dinheiro.Formatar(p)}).";
    }

    public static RecomendacaoDaMeta Recomendar(NumerosDoRdo atual, NumerosDoRdo? mesPassado, ValoresDaMeta metas, decimal? projecao, string? profissional)
    {
        ArgumentNullException.ThrowIfNull(atual);
        ArgumentNullException.ThrowIfNull(metas);
        if (metas.Vazia) return new RecomendacaoDaMeta("sem-meta", "Sem meta neste mês: informe as metas para ver a recomendação.");
        var de = profissional is null ? string.Empty : $" de {profissional}";
        if (atual.Faltas is { } faltas && metas.FaltaMaxima is { } teto && faltas > teto)
        {
            return new RecomendacaoDaMeta("faltas", $"Faltas{de} em {Pct(faltas)}, acima da meta de {Pct(teto)}", "Ver quem confirmar", "recepcao/rodada");
        }

        if (atual.Ocupacao is { } ocupacao && metas.OcupacaoMinima is { } minima && ocupacao < minima)
        {
            var vagos = Quantos(atual.Vagos, "horário vago", "horários vagos");
            return Queda(ocupacao, mesPassado?.Ocupacao) is { } queda && queda >= QuedaQueAvisa
                ? new RecomendacaoDaMeta("ocupacao-caiu", $"A ocupação{de} caiu {queda}%: {vagos}", "Abrir a agenda", "recepcao/agenda")
                : new RecomendacaoDaMeta("ocupacao", $"Ocupação{de} em {Pct(ocupacao)}, abaixo da meta de {Pct(minima)}: {vagos}", "Abrir a agenda", "recepcao/agenda");
        }

        if (projecao is { } p && metas.Receita is { } receita && CalculoDaMeta.Percentual(p, receita) < RitmoQueAvisa)
        {
            return new RecomendacaoDaMeta("receita", $"No ritmo atual, a receita{de} fecha o mês em {CalculoDaMeta.Percentual(p, receita)}% da meta", "Chamar pacientes de volta", "recepcao/retencao");
        }

        if (atual.Ticket is { } ticket && metas.TicketMedio is { } alvo && ticket < alvo)
        {
            return new RecomendacaoDaMeta("ticket", $"Ticket médio{de} em {Dinheiro.Formatar(ticket)}, abaixo da meta de {Dinheiro.Formatar(alvo)}", "Ver os preços", "configuracao/servicos-e-precos");
        }

        return new RecomendacaoDaMeta("em-dia", "Tudo dentro das metas do mês.");
    }

    /// <summary>A queda relativa contra o mês passado, em % inteiro; nula sem base ou quando não caiu.</summary>
    public static int? Queda(decimal atual, decimal? antes) =>
        antes is { } a && a > 0m && atual < a ? (int)Math.Round((a - atual) * 100m / a, MidpointRounding.AwayFromZero) : null;

    private static LinhaDaMeta Linha(IndicadorDaMeta indicador, string rotulo, TipoDaColuna tipo, decimal? atual, decimal? meta, decimal? mesPassado, (decimal? Valor, int Meses) media,
        string? apoio, bool teto = false)
    {
        var situacao = meta is not { } m ? SituacaoDaMeta.SemMeta
            : atual is not { } a ? SituacaoDaMeta.SemDado
            : (teto ? a <= m : a >= m) ? SituacaoDaMeta.Dentro : SituacaoDaMeta.Fora;
        int? atingido = !teto && meta is { } alvo && atual is { } valor ? CalculoDaMeta.Percentual(valor, alvo) : null;
        return new LinhaDaMeta(indicador, rotulo, tipo, atual, meta, mesPassado, media.Valor, situacao, atingido, apoio, media.Meses);
    }

    /// <summary>
    /// A regra única das médias de 3 meses, igual nos quatro indicadores: só os meses com dado (<see cref="NumerosDoRdo.TemDado"/>) e,
    /// deles, os que têm o número (mês sem atendimento com valor não tem ticket). Devolve a média, com duas casas, e quantos meses entraram.
    /// </summary>
    public static (decimal? Valor, int Meses) Media(IReadOnlyList<NumerosDoRdo> meses, Func<NumerosDoRdo, decimal?> valor)
    {
        ArgumentNullException.ThrowIfNull(meses);
        ArgumentNullException.ThrowIfNull(valor);
        var com = meses.Where(m => m.TemDado).Select(valor).Where(v => v is not null).Select(v => v!.Value).ToList();
        return (com.Count == 0 ? null : Math.Round(com.Average(), 2, MidpointRounding.AwayFromZero), com.Count);
    }

    private static string Pct(decimal valor) => valor.ToString("0.#", PtBr) + "%";

    private static string Quantos(int n, string um, string varios) => n == 1 ? $"1 {um}" : $"{n} {varios}";
}
