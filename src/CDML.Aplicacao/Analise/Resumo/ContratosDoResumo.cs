namespace CDML.Aplicacao.Analise.Resumo;

/// <summary>Os horários de hoje, pela situação na agenda. O cancelado não conta em nenhum.</summary>
/// <param name="Marcadas">Todo horário de hoje que não foi cancelado (inclui a falta já registrada).</param>
/// <param name="Confirmadas">Confirmou ou já veio: confirmado, chegou, em atendimento ou atendido.</param>
/// <param name="Chegaram">Chegou, em atendimento ou atendido.</param>
public sealed record ConsultasDeHoje(int Marcadas, int Confirmadas, int Chegaram, int Atendidas, int Faltas);

/// <summary>
/// O comparecimento num período: atendidos ÷ (atendidos + faltas), a mesma base da taxa de faltas dos Indicadores e do Radar
/// (<see cref="RegraDosAtendimentos"/>, D070). O cancelado e o que ainda não aconteceu não entram.
/// </summary>
public sealed record Comparecimento(int Atendidos, int Faltas)
{
    public static readonly Comparecimento Nenhum = new(0, 0);

    /// <summary>Em %, uma casa, meio para longe do zero; nulo sem horário resolvido (nunca um 0% ou 100% inventado).</summary>
    public decimal? Percentual => RegrasDoResumo.Percentual(Atendidos, Faltas);
}

/// <summary>O comparecimento de um dia que já acabou (o último com atendimento ou falta antes de hoje).</summary>
public sealed record ComparecimentoDoDia(DateOnly Dia, Comparecimento Comparecimento);

/// <summary>
/// O custo das faltas: o que deixou de entrar pelos horários em que o paciente faltou (<see cref="RegrasDoResumo.CustoDaFalta"/>).
/// </summary>
/// <param name="Faltas">Quantos horários terminaram em falta.</param>
/// <param name="Valor">A soma do custo das faltas com preço.</param>
/// <param name="SemPreco">Faltas sem preço na tabela do particular nem do convênio: contam em <see cref="Faltas"/>, ficam fora do valor.</param>
/// <param name="SemCusto">Faltas que não custaram nada: o paciente pagou ao marcar (e o valor ficou) ou a sessão é de pacote já pago.</param>
public sealed record CustoDasFaltas(int Faltas, decimal Valor, int SemPreco, int SemCusto)
{
    public static readonly CustoDasFaltas Nenhum = new(0, 0m, 0, 0);
}

/// <summary>A receita de hoje: a prevista pela agenda (a mesma do relatório Receita prevista) e a recebida até agora (a do RDO).</summary>
/// <param name="Prevista">Horários de hoje não cancelados nem faltas × o preço (particular, pacote e convênio).</param>
/// <param name="SemPreco">Horários de hoje sem preço na tabela: contam na agenda, ficam fora da prevista.</param>
/// <param name="Recebida">O que entrou hoje, menos o estornado e o devolvido (o "Recebido" do RDO e do Radar).</param>
public sealed record ReceitaDoDia(decimal Prevista, int SemPreco, decimal Recebida);

/// <summary>Uma linha da tabela por profissional.</summary>
/// <param name="ReceitaDoMes">O faturado do mês (do dia 1º até hoje): o valor dos atendimentos feitos, o mesmo "Faturado" do RDO.</param>
/// <param name="FaltasDoMes">As faltas do mês e o custo delas.</param>
public sealed record ProfissionalNoResumo(Guid Id, string Nome, int MarcadasHoje, int AtendidasHoje, Comparecimento Ultimos30Dias, decimal ReceitaDoMes,
    CustoDasFaltas FaltasDoMes);

/// <summary>
/// O resumo do dia da gestão (v115): como a clínica está hoje, numa leitura. Só o que o Início não mostrava (a agenda, o comparecimento,
/// o custo das faltas, a receita prevista contra a recebida e a tabela por profissional); o dinheiro com data (vencido, a pagar) e o que
/// pede ação ficam no painel e em "Precisa de você", uma porta por pergunta. Todo número vem de uma leitura que já existe (o relatório
/// Receita prevista, o RDO e o Radar), para bater com as outras telas.
/// </summary>
/// <param name="UltimoDia">O último dia antes de hoje com atendimento ou falta, nos últimos 30 dias; nulo sem nenhum.</param>
public sealed record ResumoDaGestao(
    DateOnly Dia,
    ConsultasDeHoje Consultas,
    Comparecimento Ultimos30Dias,
    ComparecimentoDoDia? UltimoDia,
    CustoDasFaltas FaltasDoMes,
    ReceitaDoDia Receita,
    IReadOnlyList<ProfissionalNoResumo> Profissionais)
{
    /// <summary>A clínica sem horário hoje, no mês nem nos últimos 30 dias: o resumo diz isso numa frase, sem zeros.</summary>
    public bool SemMovimento => Consultas.Marcadas == 0 && Ultimos30Dias.Atendidos + Ultimos30Dias.Faltas == 0 && Profissionais.Count == 0;
}

/// <summary>Leitura do resumo do dia da gestão. Só leitura; pede Financeiro.Ver.</summary>
public interface IResumoDaGestao
{
    Task<ResumoDaGestao> DeHojeAsync(CancellationToken ct = default);
}
