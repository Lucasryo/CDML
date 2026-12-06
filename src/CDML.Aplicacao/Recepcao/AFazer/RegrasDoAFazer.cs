using System.Globalization;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using Cob = CDML.Aplicacao.Cobranca.PermissoesDaCobranca;
using Pen = CDML.Aplicacao.Recepcao.PermissoesDasPendencias;
using Rec = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Aplicacao.Recepcao.AFazer;

/// <summary>Um tipo de sugestão: as permissões do PRÓPRIO ato (todas; lição B19) e o recurso da área de onde o ato vem.</summary>
public sealed record DefinicaoDaSugestao(TipoDeSugestao Tipo, string Prefixo, IReadOnlyList<string> Permissoes, string Recurso, string Nome);

/// <summary>
/// As regras do "A fazer agora", num lugar só (docs/decisoes/acoes-sugeridas.md): quem vê cada tipo, a chave estável de cada
/// sugestão, a ordem (urgência, depois dinheiro, depois a data) e as frases do "por quê". Puras: o serviço lê os fatos e chama.
/// </summary>
public static class RegrasDoAFazer
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>O recurso da fila inteira (Configuração › Recursos).</summary>
    public const string Recurso = RecursosDoAFazer.AFazer;

    /// <summary>Até quantos dias à frente uma vaga liberada por cancelamento é oferecida a quem espera.</summary>
    public const int DiasDaVaga = 7;

    /// <summary>No máximo quantas vagas liberadas são conferidas com a lista de espera numa leitura (as mais próximas primeiro).</summary>
    public const int VagasConferidas = 20;

    /// <summary>Quantos horários o detalhe do "confirmar" lista.</summary>
    public const int HorariosNoDetalhe = 12;

    /// <summary>Atraso a partir do qual a conta vencida sobe de urgência.</summary>
    public const int DiasDeAtrasoUrgente = 30;

    public static IReadOnlyList<DefinicaoDaSugestao> Tipos { get; } =
    [
        new(TipoDeSugestao.Vaga, "vaga", [Rec.Ver, Rec.ListaDeEspera], CatalogoDeRecursos.Agenda, "Vagas"),
        new(TipoDeSugestao.Falta, "falta", [Rec.Ver, Rec.Agendar], CatalogoDeRecursos.Agenda, "Faltas"),
        new(TipoDeSugestao.Confirmar, "confirmar", [Rec.Ver, Rec.Agendar], CatalogoDeRecursos.Agenda, "Confirmar"),
        new(TipoDeSugestao.Cobrar, "cobrar", [Cob.EnviarManual], CatalogoDeRecursos.ReguaDeCobranca, "Cobrar"),
        new(TipoDeSugestao.Retorno, "retorno", [Pen.RetornosDevidos, Rec.Agendar], CatalogoDeRecursos.RecadosEPendencias, "Retornos"),
    ];

    public static DefinicaoDaSugestao Definicao(TipoDeSugestao tipo) => Tipos.First(t => t.Tipo == tipo);

    /// <summary>Os tipos que valem para a pessoa: tem todas as permissões do ato e o recurso da área está ligado.</summary>
    public static IReadOnlyList<TipoDeSugestao> QueValem(Func<string, bool> pode, IReadOnlySet<string> desligados)
    {
        ArgumentNullException.ThrowIfNull(pode);
        ArgumentNullException.ThrowIfNull(desligados);
        if (desligados.Contains(Recurso)) return [];
        return Tipos.Where(t => t.Permissoes.All(pode) && !desligados.Contains(t.Recurso)).Select(t => t.Tipo).ToList();
    }

    // ───────────── Chaves ─────────────

    public static string ChaveDaFalta(Guid agendamentoId) => $"falta:{agendamentoId:N}";

    public static string ChaveDaVaga(VagaPedida v)
    {
        ArgumentNullException.ThrowIfNull(v);
        return $"vaga:{v.ProfissionalId:N}:{v.Data:yyyyMMdd}:{v.Inicio:HHmm}";
    }

    public static string ChaveDoConfirmar(DateOnly dia) => $"confirmar:{dia:yyyyMMdd}";

    /// <summary>
    /// Pelo devedor, pela parcela mais antiga e por quantas parcelas vencidas: pagou a antiga e sobrou outra vencida, a sugestão é
    /// outra (volta à fila); venceu mais uma parcela (a dívida cresceu), também volta (v115, revisão: a dispensa de 1 parcela não
    /// vale para 2). Ver <see cref="DecisaoVale"/>.
    /// </summary>
    public static string ChaveDoCobrar(Guid devedorId, DateOnly vencimentoMaisAntigo, int parcelas) =>
        $"{BaseDoCobrar(devedorId, vencimentoMaisAntigo)}:{parcelas.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>O começo da chave do cobrar (devedor e parcela mais antiga), sem a contagem.</summary>
    public static string BaseDoCobrar(Guid devedorId, DateOnly vencimentoMaisAntigo) => $"cobrar:{devedorId:N}:{vencimentoMaisAntigo:yyyyMMdd}";

    /// <summary>O tamanho da <see cref="BaseDoCobrar"/> ("cobrar:" + 32 + ":" + 8): a leitura das decisões compara por ele.</summary>
    public const int TamanhoDaBaseDoCobrar = 48;

    /// <summary>
    /// A decisão gravada com a chave <paramref name="decidida"/> vale para a sugestão de chave <paramref name="atual"/>? A mesma chave,
    /// sempre. No cobrar, também a decisão do mesmo devedor e da mesma parcela mais antiga tomada quando havia AO MENOS tantas parcelas
    /// quanto agora (pagou uma das novas: a dispensa continua); com menos parcelas na decisão, a dívida cresceu e a sugestão volta.
    /// </summary>
    public static bool DecisaoVale(string decidida, string atual)
    {
        ArgumentNullException.ThrowIfNull(decidida);
        ArgumentNullException.ThrowIfNull(atual);
        if (string.Equals(decidida, atual, StringComparison.Ordinal)) return true;
        if (!atual.StartsWith("cobrar:", StringComparison.Ordinal) || atual.Length <= TamanhoDaBaseDoCobrar || decidida.Length <= TamanhoDaBaseDoCobrar) return false;
        if (!string.Equals(decidida[..TamanhoDaBaseDoCobrar], atual[..TamanhoDaBaseDoCobrar], StringComparison.Ordinal)) return false;
        return ParcelasDa(decidida) is { } antes && ParcelasDa(atual) is { } agora && antes >= agora;
    }

    private static int? ParcelasDa(string chave) =>
        chave.Length > TamanhoDaBaseDoCobrar + 1 && chave[TamanhoDaBaseDoCobrar] == ':'
        && int.TryParse(chave.AsSpan(TamanhoDaBaseDoCobrar + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    public static string ChaveDoRetorno(Guid retornoId) => $"retorno:{retornoId:N}";

    /// <summary>O tipo pela chave (o que vem antes do primeiro ":"); nulo se a chave não é de sugestão.</summary>
    public static TipoDeSugestao? TipoDa(string? chave)
    {
        if (string.IsNullOrWhiteSpace(chave)) return null;
        var i = chave.IndexOf(':', StringComparison.Ordinal);
        if (i <= 0 || i == chave.Length - 1) return null;
        var prefixo = chave[..i];
        return Tipos.FirstOrDefault(t => t.Prefixo == prefixo)?.Tipo;
    }

    // ───────────── Ordem ─────────────

    /// <summary>
    /// A urgência fixa de cada tipo (menor primeiro). A vaga de hoje some se ninguém agir; quem faltou esfria a cada dia; o
    /// confirmar vence amanhã; a conta muito atrasada pesa mais; o retorno vencido antes do que ainda vence.
    /// </summary>
    public static int Urgencia(TipoDeSugestao tipo, DateOnly hoje, DateOnly? data = null, int diasDeAtraso = 0, EstadoDoRetorno? retorno = null) => tipo switch
    {
        TipoDeSugestao.Vaga => data == hoje ? 10 : 30,
        TipoDeSugestao.Falta => 20,
        TipoDeSugestao.Confirmar => 25,
        TipoDeSugestao.Cobrar => diasDeAtraso > DiasDeAtrasoUrgente ? 35 : 40,
        TipoDeSugestao.Retorno => retorno == EstadoDoRetorno.Vencido ? 45 : 50,
        _ => 90,
    };

    /// <summary>A ordem da fila: urgência; no empate, mais dinheiro primeiro; depois a data e a hora mais cedo; depois o nome.</summary>
    public static IReadOnlyList<SugestaoNaTela> Ordenar(IEnumerable<SugestaoNaTela> sugestoes) =>
        sugestoes.OrderBy(s => s.Urgencia)
            .ThenByDescending(s => s.Valor ?? 0m)
            .ThenBy(s => s.Data ?? DateOnly.MaxValue)
            .ThenBy(s => s.Hora ?? TimeOnly.MaxValue)
            .ThenBy(s => s.Quem, StringComparer.Create(PtBr, true))
            .ThenBy(s => s.Chave, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// Separa o que fica na fila do que foi deixado: vale a decisão MAIS RECENTE que vale para a sugestão (<see cref="DecisaoVale"/>);
    /// dispensada sai, adiada sai até o dia (no dia, volta), reaberta fica. Decisão de chave que não é mais sugestão (já resolvida)
    /// não aparece em lugar nenhum. A mesma pessoa não aparece duas vezes por falta e retorno: o "Oferecer novo horário" da falta
    /// já resolve o retorno (v115, revisão), e o "por quê" da falta avisa do retorno.
    /// </summary>
    public static (IReadOnlyList<SugestaoNaTela> NaFila, IReadOnlyList<SugestaoDeixada> Deixadas) Separar(
        IEnumerable<SugestaoNaTela> sugestoes, IEnumerable<DecisaoSobreSugestao> decisoes, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(sugestoes);
        ArgumentNullException.ThrowIfNull(decisoes);
        var todas = decisoes.ToList();
        var naFila = new List<SugestaoNaTela>();
        var deixadas = new List<SugestaoDeixada>();
        foreach (var s in sugestoes)
        {
            var d = todas.Where(x => DecisaoVale(x.Chave, s.Chave)).MaxBy(x => x.Em);
            if (d is not null && d.TiraDaFila(hoje))
            {
                deixadas.Add(new SugestaoDeixada(s, d.Decisao, d.Ate, d.Motivo, d.PorNome, d.Em));
            }
            else
            {
                naFila.Add(s);
            }
        }

        return (Ordenar(UmaVezPorPessoa(naFila)), deixadas.OrderByDescending(x => x.Em).ToList());
    }

    /// <summary>O retorno de quem já tem a falta na fila sai; a falta ganha o aviso do retorno no "por quê".</summary>
    public static List<SugestaoNaTela> UmaVezPorPessoa(IReadOnlyList<SugestaoNaTela> naFila)
    {
        ArgumentNullException.ThrowIfNull(naFila);
        var comFalta = naFila.Where(s => s.Tipo == TipoDeSugestao.Falta && s.PacienteId is not null).Select(s => s.PacienteId!.Value).ToHashSet();
        var retornoDe = naFila.Where(s => s.Tipo == TipoDeSugestao.Retorno && s.PacienteId is { } p && comFalta.Contains(p)).Select(s => s.PacienteId!.Value).ToHashSet();
        return naFila.Where(s => !(s.Tipo == TipoDeSugestao.Retorno && s.PacienteId is { } p && comFalta.Contains(p)))
            .Select(s => s.Tipo == TipoDeSugestao.Falta && s.PacienteId is { } p && retornoDe.Contains(p) ? s with { PorQue = $"{s.PorQue} {TambemRetorno}" } : s)
            .ToList();
    }

    /// <summary>O aviso na falta de quem também tem retorno devido (a mesma ligação resolve os dois).</summary>
    public const string TambemRetorno = "Também tem retorno devido: marque os dois na mesma ligação.";

    /// <summary>
    /// As faltas fora da janela de sempre (hoje e o último dia de atendimento) que voltam à fila pela decisão (v115, revisão: a
    /// falta adiada não voltava, porque no dia do "volta" ela já tinha saído da janela). Vale a decisão mais recente de cada chave:
    /// adiada (ainda adiada, fica nas deixadas para reabrir; vencida há pouco, volta à fila pelo tempo de uma falta nova) ou reaberta
    /// na janela. Os ids dos horários.
    /// </summary>
    public static IReadOnlyList<Guid> FaltasQueVoltam(IEnumerable<DecisaoSobreSugestao> decisoesDeFalta, DateOnly desde)
    {
        ArgumentNullException.ThrowIfNull(decisoesDeFalta);
        return decisoesDeFalta.Where(d => d.Chave.StartsWith("falta:", StringComparison.Ordinal))
            .GroupBy(d => d.Chave, StringComparer.Ordinal).Select(g => g.MaxBy(d => d.Em)!)
            .Where(d => d.Decisao switch
            {
                DecisaoDaSugestao.Adiada => d.Ate is { } ate && ate >= desde,
                DecisaoDaSugestao.Reaberta => LeituraDasEntradasESaidas.DiaNaClinica(d.Em) >= desde,
                _ => false,
            })
            .Select(d => Guid.TryParseExact(d.Chave["falta:".Length..], "N", out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToList();
    }

    // ───────────── Frases ─────────────

    public static string Dia(DateOnly data, DateOnly hoje) =>
        data == hoje ? "hoje" : data == hoje.AddDays(-1) ? "ontem" : data == hoje.AddDays(1) ? "amanhã" : data.ToString("dd/MM", PtBr);

    public static string Hora(TimeOnly hora) => hora.ToString("HH:mm", PtBr);

    public static string PorQueDaFalta(DateOnly data, TimeOnly hora, string profissional, DateOnly hoje) =>
        $"Faltou {Dia(data, hoje)} às {Hora(hora)} com {profissional} e não tem outro horário marcado.";

    public static string PorQueDaVaga(DateOnly data, TimeOnly hora, string profissional, int combinam, DateOnly hoje) =>
        $"O horário de {Dia(data, hoje)} às {Hora(hora)} com {profissional} vagou (cancelamento) e {Quantos(combinam, "pessoa da lista de espera combina", "pessoas da lista de espera combinam")}.";

    public static string PorQueDoConfirmar(DateOnly dia, DateOnly hoje) =>
        $"Horários de {DiaQueVem(dia, hoje)} ainda sem confirmação de presença.";

    public static string QuemConfirmar(int horarios) => Quantos(horarios, "paciente", "pacientes");

    public static string PorQueDoCobrar(int parcelas, int diasDeAtraso, bool pediuParaNaoReceber, string? motivoDaRegua)
    {
        var conta = $"{Quantos(parcelas, "parcela vencida", "parcelas vencidas")} há {Quantos(diasDeAtraso, "dia", "dias")}";
        if (pediuParaNaoReceber) return $"{conta}; pediu para não receber mensagens: cobrar pessoalmente.";
        return string.IsNullOrWhiteSpace(motivoDaRegua) ? $"{conta} e a régua não tem próximo passo." : $"{conta} e a régua não tem próximo passo ({Minuscula(motivoDaRegua.Trim().TrimEnd('.'))}).";
    }

    public static string PorQueDoRetorno(RetornoNaTela r, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(r);
        var prazo = r.Estado == EstadoDoRetorno.Vencido ? $"o prazo venceu em {r.Prazo.ToString("dd/MM", PtBr)}" : $"o prazo vence {(r.Prazo == hoje ? "hoje" : $"em {r.Prazo.ToString("dd/MM", PtBr)}")}";
        return $"{RegrasDoRetorno.Rotulo(r.Origem)} com {r.ComQuem}: {prazo} e não há horário marcado.";
    }

    /// <summary>"Oferecer a Ana": o primeiro nome de quem está primeiro na lista de espera.</summary>
    public static string AcaoDaVaga(string paciente)
    {
        var nome = (paciente ?? string.Empty).Trim();
        var primeiro = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return string.IsNullOrEmpty(primeiro) ? "Oferecer a vaga" : $"Oferecer a {primeiro}";
    }

    public const string AcaoDaFalta = "Oferecer novo horário";
    public const string AcaoDoConfirmar = "Confirmar";
    public const string AcaoDoCobrar = "Cobrar";
    public const string AcaoDoRetorno = "Agendar retorno";

    /// <summary>"amanhã" quando o próximo dia de atendimento é o dia seguinte; senão o dia da semana (o mesmo do cartão Agora).</summary>
    public static string DiaQueVem(DateOnly proximo, DateOnly hoje) => Apoio.RegrasDoAgora.DiaQueVem(hoje, proximo);

    private static string Quantos(int n, string um, string varios) => n == 1 ? $"1 {um}" : $"{n.ToString(PtBr)} {varios}";

    private static string Minuscula(string texto) => texto.Length == 0 ? texto : char.ToLower(texto[0], PtBr) + texto[1..];
}
