namespace CDML.Dominio.Cobranca;

/// <summary>
/// A régua parada para um devedor até uma data: promessa de pagamento ou pedido do paciente.
/// Registrada por alguém da equipe; vale para todas as parcelas dele. Passada a data sem
/// pagamento, a régua volta sozinha e, se era promessa, a equipe recebe um aviso.
/// </summary>
public sealed class PausaDaCobranca
{
    public const int MaiorPrazoEmDias = 90;

    private PausaDaCobranca()
    {
        Observacao = string.Empty;
        RegistradaPorNome = string.Empty;
    }

    public PausaDaCobranca(
        Guid id,
        Guid devedorId,
        MotivoDaPausa motivo,
        DateOnly ate,
        string? observacao,
        DateOnly hoje,
        DateTimeOffset agora,
        Guid? registradaPorId,
        string registradaPorNome)
    {
        if (ate < hoje)
        {
            throw new RegraDaCobrancaException("A data da pausa já passou. Escolha hoje ou um dia à frente.");
        }

        if (ate > hoje.AddDays(MaiorPrazoEmDias))
        {
            throw new RegraDaCobrancaException($"A pausa vai no máximo {MaiorPrazoEmDias} dias à frente. Para mais tempo, registre um acordo no financeiro.");
        }

        Id = id;
        DevedorId = devedorId;
        Motivo = motivo;
        Ate = ate;
        Observacao = (observacao ?? string.Empty).Trim();
        RegistradaEm = agora;
        RegistradaPorId = registradaPorId;
        RegistradaPorNome = registradaPorNome;
    }

    public Guid Id { get; private set; }

    public Guid DevedorId { get; private set; }

    public MotivoDaPausa Motivo { get; private set; }

    /// <summary>Último dia da pausa (inclusive). No dia seguinte, a régua volta.</summary>
    public DateOnly Ate { get; private set; }

    public string Observacao { get; private set; }

    public DateTimeOffset RegistradaEm { get; private set; }

    public Guid? RegistradaPorId { get; private set; }

    public string RegistradaPorNome { get; private set; }

    public DateTimeOffset? EncerradaEm { get; private set; }

    public string? EncerradaPorNome { get; private set; }

    /// <summary>A equipe já foi avisada de que a promessa venceu sem pagamento.</summary>
    public bool AvisoDeVencimentoGerado { get; private set; }

    public bool AtivaEm(DateOnly dia) => EncerradaEm is null && dia <= Ate;

    /// <summary>Promessa vencida, ainda não avisada à equipe.</summary>
    public bool PromessaVencidaSemAvisoEm(DateOnly dia) =>
        Motivo == MotivoDaPausa.PromessaDePagamento && EncerradaEm is null && dia > Ate && !AvisoDeVencimentoGerado;

    public void Encerrar(DateTimeOffset agora, string porNome)
    {
        if (EncerradaEm is not null)
        {
            throw new RegraDaCobrancaException("Esta pausa já foi encerrada.");
        }

        EncerradaEm = agora;
        EncerradaPorNome = porNome;
    }

    public void MarcarAvisoDeVencimentoGerado() => AvisoDeVencimentoGerado = true;
}

/// <summary>
/// O devedor pediu para não receber mensagens de cobrança (opt-out). A régua não fala mais com ele
/// por e-mail nem por WhatsApp; cada etapa vira tarefa para a equipe decidir, sem esconder a dívida.
/// </summary>
public sealed class RecusaDeContato
{
    private RecusaDeContato()
    {
        Observacao = string.Empty;
        RegistradaPorNome = string.Empty;
    }

    public RecusaDeContato(Guid id, Guid devedorId, string? observacao, DateTimeOffset agora, Guid? registradaPorId, string registradaPorNome)
    {
        Id = id;
        DevedorId = devedorId;
        Observacao = (observacao ?? string.Empty).Trim();
        RegistradaEm = agora;
        RegistradaPorId = registradaPorId;
        RegistradaPorNome = registradaPorNome;
    }

    public Guid Id { get; private set; }

    public Guid DevedorId { get; private set; }

    public string Observacao { get; private set; }

    public DateTimeOffset RegistradaEm { get; private set; }

    public Guid? RegistradaPorId { get; private set; }

    public string RegistradaPorNome { get; private set; }

    public DateTimeOffset? RetiradaEm { get; private set; }

    public string? RetiradaPorNome { get; private set; }

    public bool Ativa => RetiradaEm is null;

    public void Retirar(DateTimeOffset agora, string porNome)
    {
        if (RetiradaEm is not null)
        {
            throw new RegraDaCobrancaException("Este pedido já foi retirado.");
        }

        RetiradaEm = agora;
        RetiradaPorNome = porNome;
    }
}

/// <summary>Trilha de auditoria da régua, gravada no mesmo salvamento do ato. Quem assina é quem fez login.</summary>
public sealed class RegistroDaTrilhaDeCobranca
{
    private RegistroDaTrilhaDeCobranca()
    {
        UsuarioNome = string.Empty;
        Acao = string.Empty;
        Detalhe = string.Empty;
    }

    public RegistroDaTrilhaDeCobranca(Guid id, DateTimeOffset em, Guid? usuarioId, string usuarioNome, string acao, Guid? alvoId, string detalhe)
    {
        Id = id;
        Em = em;
        UsuarioId = usuarioId;
        UsuarioNome = usuarioNome;
        Acao = acao;
        AlvoId = alvoId;
        Detalhe = detalhe;
    }

    public Guid Id { get; private set; }

    public DateTimeOffset Em { get; private set; }

    /// <summary>Nulo quando foi a própria régua, em segundo plano.</summary>
    public Guid? UsuarioId { get; private set; }

    public string UsuarioNome { get; private set; }

    public string Acao { get; private set; }

    public Guid? AlvoId { get; private set; }

    public string Detalhe { get; private set; }
}
