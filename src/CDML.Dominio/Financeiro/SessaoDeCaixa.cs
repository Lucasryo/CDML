namespace CDML.Dominio.Financeiro;

/// <summary>
/// O caixa de um operador num caixa físico (gaveta): abre com a contagem, recebe e paga em espécie,
/// tem sangria e suprimento, e fecha com a contagem. A diferença entre o contado e o esperado vira
/// um movimento de diferença de caixa, com justificativa. Sessão fechada não recebe movimento;
/// reabrir é ato do gestor, com motivo.
/// </summary>
public sealed class SessaoDeCaixa
{
    private SessaoDeCaixa()
    {
        OperadorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ContaFinanceiraId { get; private set; }

    public Guid? OperadorId { get; private set; }

    public string OperadorNome { get; private set; }

    public DateTimeOffset AbertaEm { get; private set; }

    public DateOnly DataDeAbertura { get; private set; }

    public decimal SaldoEsperadoNaAbertura { get; private set; }

    public decimal ContadoNaAbertura { get; private set; }

    public string? JustificativaNaAbertura { get; private set; }

    public DateTimeOffset? FechadaEm { get; private set; }

    public decimal? SaldoEsperadoNoFechamento { get; private set; }

    public decimal? ContadoNoFechamento { get; private set; }

    public string? JustificativaNoFechamento { get; private set; }

    public DateTimeOffset? ReabertaEm { get; private set; }

    public string? ReabertaPorNome { get; private set; }

    public string? MotivoDaReabertura { get; private set; }

    public bool Aberta => FechadaEm is null;

    public decimal DiferencaNaAbertura => ContadoNaAbertura - SaldoEsperadoNaAbertura;

    public decimal? DiferencaNoFechamento => ContadoNoFechamento - SaldoEsperadoNoFechamento;

    public static SessaoDeCaixa Abrir(Guid contaId, Autor operador, decimal saldoEsperado, decimal contado, string? justificativa, DateOnly hoje, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(operador);
        ConferirContagem(contado, saldoEsperado, justificativa, "na abertura");
        return new SessaoDeCaixa
        {
            Id = Guid.NewGuid(),
            ContaFinanceiraId = contaId,
            OperadorId = operador.Id,
            OperadorNome = operador.Nome,
            AbertaEm = agora,
            DataDeAbertura = hoje,
            SaldoEsperadoNaAbertura = saldoEsperado,
            ContadoNaAbertura = contado,
            JustificativaNaAbertura = string.IsNullOrWhiteSpace(justificativa) ? null : justificativa.Trim(),
        };
    }

    /// <summary>Fecha com a contagem e devolve a diferença (contado − esperado; zero quando bate).</summary>
    public decimal Fechar(decimal saldoEsperado, decimal contado, string? justificativa, Autor autor, DateTimeOffset agora)
    {
        ConferirOperador(autor);
        if (!Aberta)
        {
            throw new RegraVioladaException("Este caixa já está fechado.", "caixa");
        }

        ConferirContagem(contado, saldoEsperado, justificativa, "no fechamento");
        FechadaEm = agora;
        SaldoEsperadoNoFechamento = saldoEsperado;
        ContadoNoFechamento = contado;
        JustificativaNoFechamento = string.IsNullOrWhiteSpace(justificativa) ? null : justificativa.Trim();
        return contado - saldoEsperado;
    }

    public const string JustificativaDoFechamentoAutomatico = "Fechamento automático do dia (sem contagem).";

    /// <summary>
    /// Caixa simples (dono, 26/11/2026): o fechamento automático do dia, sem contagem e sem operador (o contado é o esperado). Quem
    /// lançou cada valor fica no movimento. Fechada, não faz nada (idempotente); devolve se fechou agora.
    /// </summary>
    public bool FecharAutomaticamente(decimal saldoEsperado, DateTimeOffset agora)
    {
        if (!Aberta) return false;
        FechadaEm = agora;
        SaldoEsperadoNoFechamento = saldoEsperado;
        ContadoNoFechamento = saldoEsperado;
        JustificativaNoFechamento = JustificativaDoFechamentoAutomatico;
        return true;
    }

    /// <summary>A sessão interna do dia (caixa simples): sem operador, qualquer pessoa da recepção lança; quem lançou fica no movimento.</summary>
    public bool DoDia => OperadorId is null;

    public void Reabrir(string motivo, Autor gestor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(gestor);
        if (Aberta)
        {
            throw new RegraVioladaException("Este caixa já está aberto.", "caixa");
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga o motivo da reabertura do caixa.", "motivo");
        }

        FechadaEm = null;
        SaldoEsperadoNoFechamento = null;
        ContadoNoFechamento = null;
        JustificativaNoFechamento = null;
        ReabertaEm = agora;
        ReabertaPorNome = gestor.Nome;
        MotivoDaReabertura = motivo.Trim();
    }

    /// <summary>Movimento em espécie só no caixa aberto e pelo próprio operador.</summary>
    public void ConferirMovimento(Autor autor) => ConferirMovimento(autor, false);

    /// <summary>
    /// Movimento em espécie no caixa aberto. A gaveta é uma da clínica (decisão do Chefe, 24/11/2026): quem tem a permissão de
    /// operar o caixa lança também na gaveta aberta por outra pessoa (a trilha diz quem lançou); sem ela, só o próprio operador.
    /// </summary>
    /// <returns>Verdadeiro quando o lançamento é na gaveta de outra pessoa (para a trilha).</returns>
    public bool ConferirMovimento(Autor autor, bool podeNaGavetaDaClinica)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Aberta)
        {
            throw new RegraVioladaException("Este caixa está fechado: abra o seu caixa para lançar em dinheiro.", "caixa");
        }

        if (OperadorId == autor.Id || DoDia) return false; // a sessão do dia é da clínica: qualquer um lança, sem trilha de "gaveta de outra pessoa"
        if (podeNaGavetaDaClinica) return true;
        ConferirOperador(autor);
        return false;
    }

    private void ConferirOperador(Autor autor)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (OperadorId != autor.Id)
        {
            throw new RegraVioladaException($"Este caixa é de {OperadorNome}: cada pessoa movimenta só o próprio caixa.", "caixa");
        }
    }

    private static void ConferirContagem(decimal contado, decimal esperado, string? justificativa, string momento)
    {
        if (contado < 0 || !Dinheiro.TemDuasCasas(contado))
        {
            throw new RegraVioladaException("Informe o valor contado (zero ou mais, duas casas).", "contado");
        }

        if (contado != esperado && string.IsNullOrWhiteSpace(justificativa))
        {
            throw new RegraVioladaException(
                $"O contado ({Dinheiro.Formatar(contado)}) difere do esperado ({Dinheiro.Formatar(esperado)}) {momento}: conte de novo ou explique a diferença.", "justificativa");
        }
    }
}
