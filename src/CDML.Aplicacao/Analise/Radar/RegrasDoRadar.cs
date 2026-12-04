using System.Globalization;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Radar;

/// <summary>
/// As regras do Radar do dia (v111), sem banco: cada uma recebe os fatos e devolve as linhas, com o "por que apareceu" escrito
/// pela própria regra. Os números de corte moram em <see cref="LimiaresDoRadar"/>. A ordem de <see cref="Achar"/> é a da tela:
/// primeiro o dinheiro que não bate, depois o que falta cobrar, depois o que é só diferente do normal.
/// </summary>
public static class RegrasDoRadar
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Nome(RegraDoRadar regra) => regra switch
    {
        RegraDoRadar.AtendidoSemConta => "Atendido sem conta",
        RegraDoRadar.RecebidoSemAtendimento => "Recebido de quem não foi atendido",
        RegraDoRadar.ContaDeQuemNaoVeio => "Conta de quem faltou ou cancelou",
        RegraDoRadar.RecebimentoEmDobro => "Recebimento que pode estar em dobro",
        RegraDoRadar.EstornoSemMotivoClaro => "Estorno sem motivo claro",
        RegraDoRadar.ExtraNaoRecebido => "Procedimento a mais não recebido",
        RegraDoRadar.SaiuSemPagar => "Atendido que ainda não pagou",
        RegraDoRadar.ConvenioSemGuia => "Convênio atendido sem guia",
        RegraDoRadar.FaltasAcimaDoNormal => "Faltas acima do normal",
        _ => "Movimento abaixo do normal",
    };

    public static string Reais(decimal valor) => "R$ " + valor.ToString("N2", PtBr);

    public static IReadOnlyList<AchadoDoRadar> Achar(FatosDoDia f)
    {
        ArgumentNullException.ThrowIfNull(f);
        return [.. RecebidoSemAtendimento(f), .. RecebimentoEmDobro(f), .. EstornoSemMotivoClaro(f), .. AtendidoSemConta(f), .. ContaDeQuemNaoVeio(f),
            .. ExtraNaoRecebido(f), .. SaiuSemPagar(f), .. ConvenioSemGuia(f), .. FaltasAcimaDoNormal(f), .. MovimentoAbaixoDoNormal(f)];
    }

    private static string DiaNoEndereco(FatosDoDia f) => f.Dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string NaRecepcao(FatosDoDia f, Guid agendamento) => $"recepcao?dia={DiaNoEndereco(f)}&ag={agendamento}";

    private static string NasEntradas(FatosDoDia f) => $"recepcao/caixa?dia={DiaNoEndereco(f)}";

    private static string NasContas(string paciente) => $"receber?busca={Uri.EscapeDataString(paciente)}";

    private static bool NaoVeio(HorarioNoRadar h) => h.Situacao is SituacaoDoAgendamento.Faltou or SituacaoDoAgendamento.Cancelado;

    private static bool Atendido(HorarioNoRadar h) => RegraDosAtendimentos.Atendido(h.Situacao);

    private static string OQueHouve(HorarioNoRadar h) => h.Situacao == SituacaoDoAgendamento.Faltou ? "faltou" : "cancelou";

    /// <summary>Atendido, particular, que devia gerar conta (não é pacote nem retorno sem preço), sem conta e sem recebimento.</summary>
    public static IEnumerable<AchadoDoRadar> AtendidoSemConta(FatosDoDia f) => f.Horarios
        .Where(h => Atendido(h) && !h.Convenio && !h.SemCobranca && !h.TemConta && h.Recebido == 0m)
        .Select(h => new AchadoDoRadar(RegraDoRadar.AtendidoSemConta, h.Paciente,
            "Foi atendido como particular e não tem conta nem recebimento. Não é sessão de pacote, nem retorno sem preço, nem cortesia registrada.", null, "Abrir o atendimento", NaRecepcao(f, h.Id)));

    /// <summary>Faltou ou cancelou e o dinheiro ficou no caixa.</summary>
    public static IEnumerable<AchadoDoRadar> RecebidoSemAtendimento(FatosDoDia f) => f.Horarios.Where(h => NaoVeio(h) && h.Recebido > 0m)
        .Select(h => new AchadoDoRadar(RegraDoRadar.RecebidoSemAtendimento, h.Paciente,
            $"{Maiuscula(OQueHouve(h))} e ficou com {Reais(h.Recebido)} recebido. Devolva, ou remarque usando o que já foi pago.", h.Recebido, "Ver em Entradas e saídas", NasEntradas(f)));

    /// <summary>Faltou ou cancelou e a conta (ou o extra) continua a receber.</summary>
    public static IEnumerable<AchadoDoRadar> ContaDeQuemNaoVeio(FatosDoDia f) => f.Horarios.Where(h => NaoVeio(h) && h.ContaAberta + h.ExtraAberto > 0m)
        .Select(h => new AchadoDoRadar(RegraDoRadar.ContaDeQuemNaoVeio, h.Paciente,
            $"{Maiuscula(OQueHouve(h))} e a conta de {Reais(h.ContaAberta + h.ExtraAberto)} continua a receber. Cancele a conta, ou cobre se a clínica cobra a falta.",
            h.ContaAberta + h.ExtraAberto, "Ver em Contas a receber", NasContas(h.Paciente)));

    /// <summary>
    /// O mesmo paciente, o mesmo valor, no mesmo dia, em horários diferentes (o horário marcado duas vezes e cobrado nas duas). No
    /// MESMO horário não é dobro: a consulta e o procedimento a mais podem custar igual, e o motor já recusa receber a mesma conta
    /// duas vezes. Só vê o balcão; o recebimento lançado direto em Contas a receber não entra.
    /// </summary>
    public static IEnumerable<AchadoDoRadar> RecebimentoEmDobro(FatosDoDia f) => f.Recebimentos.Where(r => r.Liquido > 0m)
        .GroupBy(r => (r.PacienteId, r.Liquido)).Where(g => g.Select(r => r.AgendamentoId).Distinct().Count() > 1)
        .Select(g => new AchadoDoRadar(RegraDoRadar.RecebimentoEmDobro, g.First().Paciente,
            $"{g.Count()} recebimentos de {Reais(g.Key.Liquido)} no mesmo dia, em horários diferentes (comprovantes {string.Join(" e ", g.Select(r => r.Numero).Order(StringComparer.Ordinal))}). Se for um atendimento só, devolva o que sobra.",
            g.Key.Liquido, "Ver em Entradas e saídas", NasEntradas(f)));

    /// <summary>Estorno ou devolução sem motivo, ou com um motivo curto demais para explicar.</summary>
    public static IEnumerable<AchadoDoRadar> EstornoSemMotivoClaro(FatosDoDia f) => f.Estornos
        .Where(e => (e.Motivo?.Trim().Length ?? 0) < LimiaresDoRadar.LetrasDoMotivoClaro)
        .Select(e => new AchadoDoRadar(RegraDoRadar.EstornoSemMotivoClaro, e.Paciente ?? e.Descricao,
            string.IsNullOrWhiteSpace(e.Motivo)
                ? $"{e.Por} estornou {Reais(e.Valor)} sem escrever o motivo."
                : $"{e.Por} estornou {Reais(e.Valor)} com o motivo \"{e.Motivo.Trim()}\", que tem menos de {LimiaresDoRadar.LetrasDoMotivoClaro} letras e não explica o que houve.",
            e.Valor, "Ver em Entradas e saídas", NasEntradas(f)));

    /// <summary>Atendido com procedimento a mais ainda a receber.</summary>
    public static IEnumerable<AchadoDoRadar> ExtraNaoRecebido(FatosDoDia f) => f.Horarios.Where(h => Atendido(h) && h.ExtraAberto > 0m)
        .Select(h => new AchadoDoRadar(RegraDoRadar.ExtraNaoRecebido, h.Paciente,
            $"Foi atendido e o procedimento a mais, de {Reais(h.ExtraAberto)}, ainda não foi recebido.", h.ExtraAberto, "Receber na Recepção do dia", NaRecepcao(f, h.Id)));

    /// <summary>Atendido, particular, com a conta do atendimento ainda a receber.</summary>
    public static IEnumerable<AchadoDoRadar> SaiuSemPagar(FatosDoDia f) => f.Horarios.Where(h => Atendido(h) && !h.Convenio && h.ContaAberta > 0m)
        .Select(h => new AchadoDoRadar(RegraDoRadar.SaiuSemPagar, h.Paciente,
            $"Foi atendido e a conta tem {Reais(h.ContaAberta)} a receber.", h.ContaAberta, "Receber na Recepção do dia", NaRecepcao(f, h.Id)));

    /// <summary>Atendido por convênio e a guia não nasceu: sem guia, o convênio não paga.</summary>
    public static IEnumerable<AchadoDoRadar> ConvenioSemGuia(FatosDoDia f) => f.Horarios.Where(h => Atendido(h) && h.Convenio && h.GuiaPendente)
        .Select(h => new AchadoDoRadar(RegraDoRadar.ConvenioSemGuia, h.Paciente,
            "Foi atendido pelo convênio e a guia não foi criada. Sem guia, o convênio não paga.", null, "Completar a guia", "faturamento/atendimentos-sem-guia"));

    /// <summary>A média das semanas que tiveram atendimento; nula com menos de <see cref="LimiaresDoRadar.SemanasMinimas"/>.</summary>
    public static MediaDoRadar? Media(IReadOnlyList<DiaComparado> semanas)
    {
        ArgumentNullException.ThrowIfNull(semanas);
        var com = semanas.Where(s => s.Atendidos > 0).ToList();   // dia sem nenhum atendido (feriado, clínica fechada) não entra na média
        if (com.Count < LimiaresDoRadar.SemanasMinimas) return null;
        var resolvidos = com.Sum(s => s.Atendidos + s.Faltas);
        return new MediaDoRadar(com.Count, Math.Round((decimal)com.Sum(s => s.Atendidos) / com.Count, 1, MidpointRounding.AwayFromZero),
            Math.Round(com.Sum(s => s.Recebido) / com.Count, 2, MidpointRounding.AwayFromZero), Taxa(com.Sum(s => s.Faltas), resolvidos));
    }

    private static decimal? Taxa(int faltas, int resolvidos) => resolvidos == 0 ? null : Math.Round(faltas * 100m / resolvidos, 1, MidpointRounding.AwayFromZero);

    /// <summary>Só no dia fechado: muitas faltas e a taxa bem acima da média do mesmo dia da semana.</summary>
    public static IEnumerable<AchadoDoRadar> FaltasAcimaDoNormal(FatosDoDia f)
    {
        if (!f.DiaFechado || Media(f.SemanasAntes) is not { TaxaDeFaltas: { } normal } media) yield break;
        var faltas = f.Horarios.Count(h => h.Situacao == SituacaoDoAgendamento.Faltou);
        var taxa = Taxa(faltas, faltas + f.Horarios.Count(Atendido));
        if (faltas < LimiaresDoRadar.FaltasMinimas || taxa is not { } doDia || doDia - normal < LimiaresDoRadar.PontosDeFaltaAcimaDaMedia) yield break;
        yield return new AchadoDoRadar(RegraDoRadar.FaltasAcimaDoNormal, "O dia inteiro",
            $"{faltas} faltas, {Pct(doDia)} dos horários resolvidos. A média das últimas {media.Semanas} semanas no mesmo dia da semana é {Pct(normal)}. "
            + $"O aviso aparece com {LimiaresDoRadar.FaltasMinimas} faltas ou mais e {LimiaresDoRadar.PontosDeFaltaAcimaDaMedia:0} pontos acima da média.",
            null, "Ver quem faltou", $"recepcao?dia={DiaNoEndereco(f)}");
    }

    /// <summary>Só no dia fechado: bem menos atendidos que a média do mesmo dia da semana.</summary>
    public static IEnumerable<AchadoDoRadar> MovimentoAbaixoDoNormal(FatosDoDia f)
    {
        if (!f.DiaFechado || Media(f.SemanasAntes) is not { } media || media.Atendidos < LimiaresDoRadar.MediaMinimaDeAtendidos) yield break;
        var atendidos = f.Horarios.Count(Atendido);
        var queda = Math.Round((media.Atendidos - atendidos) * 100m / media.Atendidos, 1, MidpointRounding.AwayFromZero);
        if (queda < LimiaresDoRadar.QuedaDosAtendidos) yield break;
        yield return new AchadoDoRadar(RegraDoRadar.MovimentoAbaixoDoNormal, "O dia inteiro",
            $"{Quantos(atendidos, "atendimento", "atendimentos")}, {Pct(queda)} abaixo da média de {media.Atendidos.ToString("0.#", PtBr)} das últimas {media.Semanas} semanas no mesmo dia da semana. "
            + $"O aviso aparece a partir de {LimiaresDoRadar.QuedaDosAtendidos:0}% de queda.",
            null, "Ver a agenda do dia", $"recepcao?dia={DiaNoEndereco(f)}");
    }

    public static string Pct(decimal valor) => valor.ToString("0.#", PtBr) + "%";

    public static string Quantos(int n, string um, string varios) => n == 1 ? $"1 {um}" : $"{n.ToString(PtBr)} {varios}";

    private static string Maiuscula(string texto) => char.ToUpper(texto[0], PtBr) + texto[1..];
}
