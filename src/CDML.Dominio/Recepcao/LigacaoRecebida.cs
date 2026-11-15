using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Por que o paciente (ou quem fala por ele) ligou. É o que o indicador de ligações conta.</summary>
public enum MotivoDaLigacao
{
    Agendar = 1,
    Remarcar = 2,
    Cancelar = 3,
    Confirmar = 4,

    /// <summary>Convênio, carteirinha, autorização.</summary>
    Convenio = 5,

    /// <summary>Resultado de exame, laudo, declaração, receita (a entrega é de outra frente; aqui só se conta).</summary>
    ResultadoOuDocumento = 6,

    /// <summary>Endereço, horário de funcionamento, quais convênios atende.</summary>
    Informacao = 7,

    /// <summary>Quer falar com alguém da clínica: vira recado.</summary>
    Recado = 8,

    Outro = 9
}

/// <summary>
/// Uma ligação recebida pela recepção: quando, de quem (se o paciente foi achado), por quê e, se resolveu algo num horário, qual.
/// Finalidade (LGPD): medir a demanda do telefone (quantas ligações, por motivo e por hora) para dimensionar a recepção e saber
/// o que o paciente procura. Não guarda o número que ligou nem conversa: a observação é administrativa, nunca clínica. Só se
/// acrescenta.
/// </summary>
public sealed class LigacaoRecebida
{
    public const int ObservacaoMaxima = 200;

    private LigacaoRecebida()
    {
        RegistradaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public DateTimeOffset RecebidaEm { get; private set; }

    /// <summary>O paciente, quando foi achado no cadastro (nulo: quem ligou não foi identificado ou ainda não é paciente).</summary>
    public Guid? PacienteId { get; private set; }

    public MotivoDaLigacao Motivo { get; private set; }

    /// <summary>O horário de que se tratou (marcado, remarcado, cancelado, confirmado), quando houve.</summary>
    public Guid? AgendamentoId { get; private set; }

    public string? Observacao { get; private set; }

    public string RegistradaPorNome { get; private set; }

    public static LigacaoRecebida Registrar(Guid? pacienteId, MotivoDaLigacao motivo, Guid? agendamentoId, string? observacao, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Enum.IsDefined(motivo))
        {
            throw new RegraVioladaException("Escolha o motivo da ligação.", "motivo");
        }

        var o = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();
        if (o?.Length > ObservacaoMaxima)
        {
            throw new RegraVioladaException($"A observação passa de {ObservacaoMaxima} caracteres: resuma (e nunca escreva dado clínico aqui).", "observacao");
        }

        if (motivo == MotivoDaLigacao.Outro && o is null)
        {
            throw new RegraVioladaException("Em \"outro\", diga em poucas palavras o que a pessoa queria.", "observacao");
        }

        return new LigacaoRecebida
        {
            Id = Guid.NewGuid(), RecebidaEm = agora, PacienteId = pacienteId == Guid.Empty ? null : pacienteId, Motivo = motivo,
            AgendamentoId = agendamentoId == Guid.Empty ? null : agendamentoId, Observacao = o, RegistradaPorNome = autor.Nome,
        };
    }

    public static string Rotulo(MotivoDaLigacao m) => m switch
    {
        MotivoDaLigacao.Agendar => "Agendar",
        MotivoDaLigacao.Remarcar => "Remarcar",
        MotivoDaLigacao.Cancelar => "Cancelar",
        MotivoDaLigacao.Confirmar => "Confirmar",
        MotivoDaLigacao.Convenio => "Convênio e autorização",
        MotivoDaLigacao.ResultadoOuDocumento => "Resultado ou documento",
        MotivoDaLigacao.Informacao => "Informação",
        MotivoDaLigacao.Recado => "Recado",
        _ => "Outro",
    };

    /// <summary>A ordem em que os motivos aparecem para escolher (o mais comum primeiro).</summary>
    public static readonly IReadOnlyList<MotivoDaLigacao> Motivos =
    [
        MotivoDaLigacao.Agendar, MotivoDaLigacao.Remarcar, MotivoDaLigacao.Cancelar, MotivoDaLigacao.Confirmar, MotivoDaLigacao.Convenio,
        MotivoDaLigacao.ResultadoOuDocumento, MotivoDaLigacao.Informacao, MotivoDaLigacao.Recado, MotivoDaLigacao.Outro,
    ];
}
