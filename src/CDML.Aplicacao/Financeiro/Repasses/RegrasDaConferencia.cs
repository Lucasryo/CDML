using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Repasses;

/// <summary>
/// O que a conferência lê de um fechamento (do mês ou do dia), já calculado pelo motor: as linhas que entram e o que o serviço
/// leu do banco (já fechado, média, o que já está em outro fechamento). Nenhuma leitura aqui: a regra é pura e testável.
/// </summary>
/// <param name="Producao">As linhas fora das guias (particular, sessões, abatimentos e ajustes).</param>
/// <param name="Guias">Os procedimentos das guias de convênio que entram.</param>
/// <param name="SemRegra">Atendimentos que ficam de fora por falta de regra.</param>
public sealed record EntradaDaConferencia(decimal Total, IReadOnlyList<LinhaDaProducao> Producao, IReadOnlyList<LinhaDeRepasse> Guias, int SemRegra)
{
    /// <summary>Por que não dá para fechar (o mês não terminou, cadastro desativado, nada a fechar), com o assunto; nulo quando dá.</summary>
    public (string Frase, AssuntoDaConferencia Assunto)? Impedimento { get; init; }

    /// <summary>"Este mês já foi fechado por Ana em 01/12/2026."; nulo quando não foi.</summary>
    public string? JaFechado { get; init; }

    /// <summary>O percentual médio (repasse ÷ o que entrou, de 0 a 100) dos últimos fechamentos do profissional.</summary>
    public decimal? MediaDoPercentual { get; init; }

    public int FechamentosNaMedia { get; init; }

    /// <summary>Linhas (atendimento ou guia) que já estão em outro fechamento vigente: o motor não deveria trazê-las.</summary>
    public int JaEmOutroFechamento { get; init; }

    /// <summary>A competência do financeiro onde a conta entra, quando a do repasse já foi fechada ("dezembro de 2026").</summary>
    public string? ContaEntraEm { get; init; }

    /// <summary>v121: a quem cada regra vale ("Todo o particular", "Particular · Retorno"), pela regra; o que falta sai "Regra do profissional".</summary>
    public IReadOnlyDictionary<Guid, string> Alcances { get; init; } = new Dictionary<Guid, string>();
}

/// <summary>
/// A conferência antes de fechar o repasse (issue #10), num lugar só: a tela mostra, e o fechamento confere de novo no servidor
/// (<see cref="Bloqueio"/> vira recusa com a mesma frase). Textos para quem não é do financeiro.
/// </summary>
public static class RegrasDaConferencia
{
    public const string TudoCerto = "Tudo certo para fechar";
    public const string Atencao = "Atenção";
    public const string NaoDa = "Não dá para fechar ainda";

    /// <summary>Quantos pontos percentuais acima da média do profissional já pedem um aviso.</summary>
    public const decimal PontosAcimaDaMedia = 15m;

    /// <summary>A média só vale com pelo menos este número de fechamentos anteriores.</summary>
    public const int FechamentosParaAMedia = 2;

    public static string Titulo(NivelDaConferencia nivel) => nivel switch
    {
        NivelDaConferencia.Bloqueio => NaoDa,
        NivelDaConferencia.Aviso => Atencao,
        _ => TudoCerto,
    };

    /// <summary>
    /// O vencimento já preenchido: o do dia vence no próprio dia (ou hoje, se o dia já passou); o do mês, no próximo dia 10
    /// (hoje, se hoje é dia 10), o costume de pagar o repasse no começo do mês seguinte.
    /// </summary>
    public static DateOnly Vencimento(DateOnly hoje, DateOnly? dia)
    {
        if (dia is { } d) return d < hoje ? hoje : d;
        var dez = new DateOnly(hoje.Year, hoje.Month, 10);
        return hoje <= dez ? dez : dez.AddMonths(1);
    }

    /// <summary>As linhas que são atendimento (particular e sessão de pacote); abatimento e ajuste não têm base.</summary>
    public static IEnumerable<LinhaDaProducao> Atendimentos(IEnumerable<LinhaDaProducao> producao) =>
        producao.Where(l => l.Origem is OrigemDaProducao.Particular or OrigemDaProducao.SessaoDePacote);

    /// <summary>O que entrou: a base das linhas de atendimento e das guias.</summary>
    public static decimal Base(EntradaDaConferencia e) => Atendimentos(e.Producao).Sum(l => l.ValorBase) + e.Guias.Sum(g => g.ValorBase);

    /// <summary>O repasse das linhas de atendimento e das guias (sem ajustes e abatimentos).</summary>
    public static decimal RepasseDosAtendimentos(EntradaDaConferencia e) => Atendimentos(e.Producao).Sum(l => l.Valor) + e.Guias.Sum(g => g.Valor);

    /// <summary>Quantos atendimentos entram: um por atendimento particular, uma por sessão e uma por guia (a contagem da lista).</summary>
    public static int QuantosEntram(EntradaDaConferencia e) =>
        e.Producao.Where(l => l.Origem == OrigemDaProducao.Particular).Select(l => l.AgendamentoId).Distinct().Count()
        + e.Producao.Count(l => l.Origem == OrigemDaProducao.SessaoDePacote) + e.Guias.Select(g => g.GuiaId).Distinct().Count();

    /// <summary>O primeiro bloqueio, o que o fechamento recusa no servidor; nulo quando dá para fechar.</summary>
    public static ItemDaConferencia? Bloqueio(EntradaDaConferencia e) => Conferir(e).FirstOrDefault(i => i.Nivel == NivelDaConferencia.Bloqueio);

    /// <summary>Cada item da conferência: os bloqueios primeiro, depois os avisos.</summary>
    public static IReadOnlyList<ItemDaConferencia> Conferir(EntradaDaConferencia e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var itens = new List<ItemDaConferencia>();
        if (e.JaFechado is { } fechado)
        {
            itens.Add(new(NivelDaConferencia.Bloqueio, AssuntoDaConferencia.Periodo, fechado));
        }
        else if (e.Impedimento is { } impedimento)
        {
            itens.Add(new(NivelDaConferencia.Bloqueio, impedimento.Assunto, impedimento.Frase));
        }
        else if (e.Total <= 0)
        {
            itens.Add(new(NivelDaConferencia.Bloqueio, AssuntoDaConferencia.SemValor, "Não há valor de repasse a fechar."));
        }

        if (e.JaEmOutroFechamento > 0)
        {
            itens.Add(new(NivelDaConferencia.Bloqueio, AssuntoDaConferencia.Duplicidade,
                $"{Plural.Contagem(e.JaEmOutroFechamento, "atendimento já está", "atendimentos já estão")} em outro fechamento. Recarregue a tela e confira antes de fechar."));
        }

        var baseTotal = Base(e);
        var repasse = RepasseDosAtendimentos(e);
        if (baseTotal > 0 && repasse > baseTotal)
        {
            itens.Add(new(NivelDaConferencia.Bloqueio, AssuntoDaConferencia.AcimaDaBase,
                $"O repasse ({Dinheiro.Formatar(repasse)}) é maior do que tudo o que entrou ({Dinheiro.Formatar(baseTotal)}). Confira as regras do profissional antes de fechar."));
        }

        AvisosDasLinhas(e, itens);
        if (baseTotal > 0 && repasse <= baseTotal && e.MediaDoPercentual is { } media && e.FechamentosNaMedia >= FechamentosParaAMedia)
        {
            var agora = Math.Round(repasse / baseTotal * 100m, 0, MidpointRounding.AwayFromZero);
            if (agora - media > PontosAcimaDaMedia)
            {
                itens.Add(new(NivelDaConferencia.Aviso, AssuntoDaConferencia.ForaDaMedia,
                    $"O repasse ficou em {agora:0}% do que entrou. Nos últimos {e.FechamentosNaMedia} fechamentos, a média foi {Math.Round(media, 0, MidpointRounding.AwayFromZero):0}%. Confira se a regra mudou."));
            }
        }

        if (e.SemRegra > 0)
        {
            itens.Add(new(NivelDaConferencia.Aviso, AssuntoDaConferencia.SemRegra,
                $"{Plural.Contagem(e.SemRegra, "atendimento sem regra de repasse fica", "atendimentos sem regra de repasse ficam")} de fora deste fechamento. Defina o valor em Valores do repasse para {(e.SemRegra == 1 ? "ele entrar" : "eles entrarem")} no próximo."));
        }

        if (e.ContaEntraEm is { } mes)
        {
            itens.Add(new(NivelDaConferencia.Aviso, AssuntoDaConferencia.Periodo,
                $"O mês do repasse já foi fechado no financeiro: a conta a pagar entra em {mes}."));
        }

        return itens.OrderByDescending(i => i.Nivel).ToList();
    }

    /// <summary>Repasse zero, base zero, repasse maior que o atendimento e o mesmo paciente e procedimento repetido na mesma data.</summary>
    private static void AvisosDasLinhas(EntradaDaConferencia e, List<ItemDaConferencia> itens)
    {
        var atendimentos = Atendimentos(e.Producao).ToList();
        var baseZero = atendimentos.Count(l => l.ValorBase == 0) + e.Guias.Count(g => g.ValorBase == 0);
        if (baseZero > 0)
        {
            itens.Add(new(NivelDaConferencia.Aviso, AssuntoDaConferencia.Zerado,
                $"{Plural.Contagem(baseZero, "atendimento entra", "atendimentos entram")} sem valor pago (R$ 0,00). Confira se o pagamento foi registrado."));
        }

        var repasseZero = atendimentos.Count(l => l.ValorBase > 0 && l.Valor == 0) + e.Guias.Count(g => g.ValorBase > 0 && g.Valor == 0);
        if (repasseZero > 0)
        {
            itens.Add(new(NivelDaConferencia.Aviso, AssuntoDaConferencia.Zerado,
                $"{Plural.Contagem(repasseZero, "atendimento entra", "atendimentos entram")} com repasse zero. Confira a regra."));
        }

        var acima = atendimentos.Count(l => l.ValorBase > 0 && l.Valor > l.ValorBase) + e.Guias.Count(g => g.ValorBase > 0 && g.Valor > g.ValorBase);
        if (acima > 0)
        {
            var regra = atendimentos.FirstOrDefault(l => l.ValorBase > 0 && l.Valor > l.ValorBase)?.Regra;
            itens.Add(new(NivelDaConferencia.Aviso, AssuntoDaConferencia.AcimaDaBase,
                $"{Plural.Contagem(acima, "atendimento tem", "atendimentos têm")} repasse maior do que o valor pago. "
                + (string.IsNullOrWhiteSpace(regra) ? "Confira a regra de valor fixo." : $"Regra usada: {regra}. Confira se está certa.")));
        }

        // O mesmo paciente com o mesmo item (o tipo de atendimento do agendamento ou o procedimento) na mesma data, em
        // atendimentos diferentes: pode ser lançamento em dobro. Dois exames diferentes no mesmo dia não são (v121).
        var repetidos = e.Producao.Where(l => l.Origem == OrigemDaProducao.Particular && l.AgendamentoId is not null)
            .GroupBy(l => (l.Data, Item: l.OQueFoiFeito ?? l.Descricao, Paciente: Paciente(l.Detalhe)))
            .Count(g => g.Select(l => l.AgendamentoId).Distinct().Count() > 1);
        if (repetidos > 0)
        {
            itens.Add(new(NivelDaConferencia.Aviso, AssuntoDaConferencia.Duplicidade,
                $"{Plural.Contagem(repetidos, "paciente aparece", "pacientes aparecem")} com o mesmo procedimento duas vezes na mesma data. Confira se não foi lançado em dobro."));
        }

        // v121: o retorno que caiu na regra geral do profissional. Só avisa: o valor não muda.
        var retornos = atendimentos.Where(l => l.Natureza == TipoDeAgendamento.Retorno && l.PelaRegraGeral && l.Valor > 0).Select(l => l.AgendamentoId).Distinct().Count();
        if (retornos > 0)
        {
            itens.Add(new(NivelDaConferencia.Aviso, AssuntoDaConferencia.SemRegra,
                retornos == 1
                    ? "Este retorno usa a regra geral do profissional. Falta uma regra para Retorno?"
                    : $"{retornos} retornos usam a regra geral do profissional. Falta uma regra para Retorno?"));
        }
    }

    /// <summary>
    /// v121: só as regras que as linhas deste fechamento usaram, uma por linha da lista (a quem vale · valor · quantos), da que
    /// mais atendeu para a que menos. Nunca a lista inteira das regras do profissional.
    /// </summary>
    public static IReadOnlyList<RegraUsadaNaConferencia> RegrasUsadas(EntradaDaConferencia e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var doParticular = Atendimentos(e.Producao).Where(l => l.RegraId is not null && l.TipoDaRegra is not null && l.ValorDaRegra is not null)
            .GroupBy(l => l.RegraId!.Value)
            .Select(g => new RegraUsadaNaConferencia(
                e.Alcances.GetValueOrDefault(g.Key, "Regra do profissional"),
                ValorNoParticular(g.First().TipoDaRegra!.Value, g.First().ValorDaRegra!.Value),
                g.Count(l => l.Origem == OrigemDaProducao.SessaoDePacote) + g.Where(l => l.Origem == OrigemDaProducao.Particular).Select(l => l.AgendamentoId).Distinct().Count(),
                g.Sum(l => l.Valor)));
        var dasGuias = e.Guias.GroupBy(g => g.RegraId)
            .Select(g => new RegraUsadaNaConferencia(
                e.Alcances.GetValueOrDefault(g.Key, "Regra do profissional"),
                RegraDeRepasse.ValorEmTexto(g.First().TipoDaRegra, g.First().ValorDaRegra),
                g.Select(x => x.GuiaId).Distinct().Count(),
                g.Sum(x => x.Valor)));
        return doParticular.Concat(dasGuias).OrderByDescending(r => r.Atendimentos).ThenBy(r => r.Alcance, StringComparer.Ordinal).ToList();
    }

    /// <summary>"50%", "R$ 150,00 por item" ou "R$ 80,00 por atendimento": no particular, o fixo de sempre conta por item.</summary>
    private static string ValorNoParticular(TipoDeRepasse tipo, decimal valor) => tipo == TipoDeRepasse.ValorFixo
        ? Dinheiro.Formatar(valor) + " por item"
        : RegraDeRepasse.ValorEmTexto(tipo, valor);

    /// <summary>O paciente do detalhe da linha do particular ("Maria Teste · recibo 12").</summary>
    private static string Paciente(string detalhe)
    {
        var i = detalhe.IndexOf(" · ", StringComparison.Ordinal);
        return i < 0 ? detalhe : detalhe[..i];
    }
}
