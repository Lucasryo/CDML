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

/// <summary>As contas com data de hoje: as mesmas do painel do Início (IConsultasDoFinanceiro.ObterPainelAsync).</summary>
public sealed record ContasDoDia(decimal AReceberHoje, int TitulosHoje, decimal AReceberVencido, int TitulosVencidos, DateOnly? VencidoMaisAntigo,
    decimal APagarHoje, int ContasAPagarHoje);

/// <summary>
/// As glosas com o prazo de recurso correndo: na vez da clínica (sem recurso ou em preparo) e com o prazo de hoje em diante. As que
/// vencem em até <see cref="Faturamento.Servicos.FilaDeGlosas.DiasDePrazoVencendo"/> dias são as que a fila de Glosas marca como "pede ação".
/// </summary>
public sealed record GlosasComPrazo(int Guias, decimal Valor, int Vencendo, DateOnly? ProximoPrazo);

/// <summary>O repasse da competência que já pode ser fechada (o mês que acabou), como a tela Repasses mostra.</summary>
public sealed record RepassesAFechar(int Ano, int Mes, decimal Valor, int Profissionais);

/// <summary>Uma linha da tabela por profissional.</summary>
/// <param name="ReceitaDoMes">O faturado do mês (do dia 1º até hoje): o valor dos atendimentos feitos, o mesmo "Faturado" do RDO.</param>
/// <param name="FaltasDoMes">As faltas do mês e o custo delas.</param>
public sealed record ProfissionalNoResumo(Guid Id, string Nome, int MarcadasHoje, int AtendidasHoje, Comparecimento Ultimos30Dias, decimal ReceitaDoMes,
    CustoDasFaltas FaltasDoMes);

/// <summary>Uma coisa que pede atenção, com a tela que resolve.</summary>
/// <param name="Chave">Estável por regra e dia, para a tela e os robôs ("radar-7-2026-12-04", "glosas").</param>
/// <param name="Apoio">De quem ou de quando ("Bia Exemplo · hoje", "3 pacientes · sexta, 04/12").</param>
/// <param name="Acao">O rótulo do botão.</param>
/// <param name="Endereco">A tela onde se resolve (relativa, sem a barra inicial).</param>
public sealed record ItemDeAtencao(string Chave, string Titulo, string Apoio, int Quantidade, decimal? Valor, string Acao, string Endereco);

/// <summary>
/// O resumo do dia da gestão (v115): como a clínica está hoje e o que pede atenção, numa leitura. Todo número vem de uma leitura que
/// já existe (o RDO, o Radar, o painel do Início, a fila de Glosas, os Repasses), para bater com as outras telas.
/// </summary>
/// <param name="UltimoDia">O último dia antes de hoje com atendimento ou falta, nos últimos 30 dias; nulo sem nenhum.</param>
/// <param name="Glosas">Nulo para quem não vê o faturamento.</param>
/// <param name="Repasses">Nulo quando o repasse não pôde ser lido aqui (sem o serviço).</param>
/// <param name="AtencaoDeFora">Quantas coisas pedem atenção além das <see cref="RegrasDoResumo.MaximoDeItensDeAtencao"/> mostradas.</param>
public sealed record ResumoDaGestao(
    DateOnly Dia,
    ConsultasDeHoje Consultas,
    Comparecimento Ultimos30Dias,
    ComparecimentoDoDia? UltimoDia,
    CustoDasFaltas FaltasDoMes,
    ReceitaDoDia Receita,
    ContasDoDia Contas,
    GlosasComPrazo? Glosas,
    RepassesAFechar? Repasses,
    IReadOnlyList<ProfissionalNoResumo> Profissionais,
    IReadOnlyList<ItemDeAtencao> Atencao,
    int AtencaoDeFora)
{
    /// <summary>A clínica sem horário no mês nem nos últimos 30 dias e sem conta com data: o resumo mostra o primeiro passo.</summary>
    public bool SemMovimento => Consultas.Marcadas == 0 && Ultimos30Dias.Atendidos + Ultimos30Dias.Faltas == 0 && Profissionais.Count == 0
        && Contas is { TitulosHoje: 0, TitulosVencidos: 0, ContasAPagarHoje: 0 };
}

/// <summary>Leitura do resumo do dia da gestão. Só leitura; pede Financeiro.Ver (as glosas, Faturamento.Ver).</summary>
public interface IResumoDaGestao
{
    Task<ResumoDaGestao> DeHojeAsync(CancellationToken ct = default);
}
