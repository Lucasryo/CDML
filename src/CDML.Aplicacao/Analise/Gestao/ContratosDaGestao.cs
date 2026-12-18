using CDML.Aplicacao.Analise.Relatorios;

namespace CDML.Aplicacao.Analise.Gestao;

/// <summary>O período e o profissional pedidos numa tela da gestão (v122). Sem profissional, a clínica inteira.</summary>
public sealed record FiltroDaGestao(DateOnly Inicio, DateOnly Fim, Guid? ProfissionalId = null);

// ═════════════ Resultado e projeção ═════════════

/// <summary>Uma parte de um número do resultado: a categoria da conta, ou o profissional do repasse.</summary>
public sealed record ParteDoResultado(string Nome, decimal Valor);

/// <summary>
/// O resultado de um período, pelo caixa: o que entrou (a regra única do "Entrou", sem transferências), os repasses pagos aos
/// profissionais e as demais contas pagas. Sobra = recebido − repasses − contas pagas.
/// </summary>
public sealed record ResultadoDoPeriodo(DateOnly Inicio, DateOnly Fim, decimal Recebido, decimal Repasses, decimal ContasPagas,
    IReadOnlyList<ParteDoResultado> RecebidoPorCategoria, IReadOnlyList<ParteDoResultado> RepassesPorProfissional, IReadOnlyList<ParteDoResultado> ContasPorCategoria)
{
    /// <summary>Tudo o que saiu: repasses mais contas pagas (o "Saiu" do Fluxo de caixa).</summary>
    public decimal Saiu => Repasses + ContasPagas;

    public decimal Sobra => Recebido - Saiu;
}

/// <summary>O resultado pedido ao lado do período anterior (o mês anterior, ou o mesmo número de dias logo antes).</summary>
public sealed record ResultadoDaGestao(ResultadoDoPeriodo Atual, ResultadoDoPeriodo Anterior);

/// <summary>
/// Um dia da projeção de caixa. <paramref name="DosHorarios"/> é o que falta receber do particular nos horários marcados para o dia
/// (se todos vierem); <paramref name="ContasAReceber"/> já vem sem a conta desses mesmos atendimentos; <paramref name="DeConvenio"/>
/// é só informação (o convênio paga depois, pela guia) e não entra no saldo.
/// </summary>
public sealed record DiaDaProjecao(DateOnly Dia, int Horarios, decimal DosHorarios, decimal ContasAReceber, decimal ContasAPagar, decimal DeConvenio, decimal Saldo)
{
    public decimal Entradas => DosHorarios + ContasAReceber;
}

/// <summary>Um bloco de até 7 dias da projeção: o que entra, o que sai e o saldo no último dia.</summary>
public sealed record SemanaDaProjecao(DateOnly Inicio, DateOnly Fim, decimal Entradas, decimal Saidas, decimal Saldo);

/// <summary>A projeção de caixa dia a dia, de hoje até <paramref name="Dias"/> dias à frente.</summary>
public sealed record ProjecaoDeCaixa(DateOnly Hoje, int Dias, decimal SaldoHoje, decimal VencidoAReceber, int HorariosSemPreco, IReadOnlyList<DiaDaProjecao> PorDia)
{
    public decimal SaldoNoFim => PorDia.Count == 0 ? SaldoHoje : PorDia[^1].Saldo;
    public decimal DosHorarios => PorDia.Sum(d => d.DosHorarios);
    public decimal ContasAReceber => PorDia.Sum(d => d.ContasAReceber);
    public decimal ContasAPagar => PorDia.Sum(d => d.ContasAPagar);
    public decimal DeConvenio => PorDia.Sum(d => d.DeConvenio);
    public DiaDaProjecao? MenorSaldo => PorDia.OrderBy(d => d.Saldo).ThenBy(d => d.Dia).FirstOrDefault();
}

/// <summary>A leitura da porta "Resultado e projeção". Só leitura; pede Gestão › ver o resultado e Financeiro.Ver.</summary>
public interface IResultadoEProjecao
{
    Task<ResultadoDaGestao> ResultadoAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default);

    /// <summary>A projeção de 30, 60 ou 90 dias (outro número é recusado).</summary>
    Task<ProjecaoDeCaixa> ProjecaoAsync(int dias, CancellationToken ct = default);
}

// ═════════════ Produção e agenda ═════════════

/// <summary>
/// A produção de um profissional no período: a mesma conta do relatório de Produção (atendidos, faturado = produzido, recebido),
/// mais o repasse do período (nulo quando o período não é um mês nem um dia) e o que fica na clínica.
/// </summary>
public sealed record ProducaoDoProfissional(Guid ProfissionalId, string Nome, int Consultas, int Exames, int SemValor, decimal Faturado, decimal Recebido, decimal? Repasse)
{
    public int Atendimentos => Consultas + Exames;
    public decimal? FicaNaClinica => RegrasDaGestao.FicaNaClinica(Recebido, Repasse);
}

/// <summary>
/// A produção por profissional. <paramref name="SemRepasse"/> diz por que o repasse não tem número, quando não tem;
/// <paramref name="ApoioDoRepasse"/> diz quando o número é prévia (o mês ainda não fechou).
/// </summary>
public sealed record ProducaoDaGestao(DateOnly Inicio, DateOnly Fim, IReadOnlyList<ProducaoDoProfissional> Profissionais, string? SemRepasse, string? ApoioDoRepasse = null)
{
    public decimal Faturado => Profissionais.Sum(p => p.Faturado);
    public decimal Recebido => Profissionais.Sum(p => p.Recebido);
    public decimal? Repasse => SemRepasse is null ? Profissionais.Sum(p => p.Repasse ?? 0m) : null;
    public decimal? FicaNaClinica => RegrasDaGestao.FicaNaClinica(Recebido, Repasse);
    public int Atendimentos => Profissionais.Sum(p => p.Atendimentos);
}

/// <summary>
/// A ocupação, as faltas e os cancelamentos de um recorte (um profissional ou um dia da semana), pelas definições do RDO:
/// agendados = marcados menos cancelados; ocupação = agendados ÷ ofertados; % falta = faltas ÷ agendados;
/// % cancelamento = cancelados ÷ (agendados + cancelados).
/// </summary>
public sealed record OcupacaoDaAgenda(string Nome, int Ofertados, int Agendados, int Atendidos, int Faltas, int Cancelados)
{
    public decimal? Ocupacao => RegrasDaGestao.Percentual(Agendados, Ofertados);
    public decimal? TaxaDeFaltas => RegrasDaGestao.Percentual(Faltas, Agendados);
    public decimal? TaxaDeCancelamento => RegrasDaGestao.Percentual(Cancelados, Agendados + Cancelados);
}

/// <summary>A agenda do período por profissional e por dia da semana (segunda primeiro), com o total.</summary>
public sealed record OcupacaoDaGestao(DateOnly Inicio, DateOnly Fim, IReadOnlyList<OcupacaoDaAgenda> PorProfissional, IReadOnlyList<OcupacaoDaAgenda> PorDiaDaSemana,
    OcupacaoDaAgenda Total);

/// <summary>Um tipo de atendimento no ranking: quantos foram realizados, o valor e o ticket médio (a regra do RDO).</summary>
public sealed record ItemDoRanking(string Atendimento, int Quantidade, decimal Valor, decimal? Ticket, int SemValor);

public sealed record RankingDaGestao(DateOnly Inicio, DateOnly Fim, IReadOnlyList<ItemDoRanking> Itens)
{
    public int Quantidade => Itens.Sum(i => i.Quantidade);
    public decimal Valor => Itens.Sum(i => i.Valor);
}

/// <summary>A leitura da porta "Produção e agenda". Só leitura; pede Gestão › ver a produção e Financeiro.Ver.</summary>
public interface IProducaoEAgenda
{
    /// <summary>Os profissionais para o filtro (os ativos), em ordem de nome.</summary>
    Task<IReadOnlyList<OpcaoDoRelatorio>> ProfissionaisAsync(CancellationToken ct = default);

    Task<ProducaoDaGestao> ProducaoAsync(FiltroDaGestao filtro, CancellationToken ct = default);

    Task<OcupacaoDaGestao> AgendaAsync(FiltroDaGestao filtro, CancellationToken ct = default);

    Task<RankingDaGestao> RankingAsync(FiltroDaGestao filtro, CancellationToken ct = default);
}
