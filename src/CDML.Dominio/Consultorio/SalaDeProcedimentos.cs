using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio;

/// <summary>O desfecho do procedimento na sala.</summary>
public enum DesfechoNaSala
{
    /// <summary>Feito pela enfermagem, na sala.</summary>
    Feito = 1,

    /// <summary>Não foi feito (o paciente recusou, foi embora, faltou material), com o motivo.</summary>
    NaoRealizado = 2,

    /// <summary>Não é da sala: o próprio profissional fez no consultório. Sai da fila, com o registro de quem tirou.</summary>
    FeitoNoConsultorio = 3,
}

/// <summary>
/// O registro da sala de procedimentos para um procedimento marcado no atendimento (curativo, medicação, nebulização): quem
/// fez, quando, com o registro no conselho (COREN) e a observação. Um por procedimento (índice único): o duplo clique não
/// registra dois. É fato do prontuário: não se apaga nem se altera. A cobrança não muda aqui: o balcão cobra o que o
/// profissional marcou.
/// </summary>
public sealed class ExecucaoNaSala
{
    public const int ObservacaoMaxima = 1000;
    public const int MotivoMaximo = 300;

    private ExecucaoNaSala()
    {
        RegistradaPorNome = string.Empty;
        RegistroNoConselho = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ProcedimentoId { get; private set; }

    public Guid AgendamentoId { get; private set; }

    public DesfechoNaSala Desfecho { get; private set; }

    /// <summary>O que foi feito e como (via, local, lote do material); no "não realizado", o motivo.</summary>
    public string? Observacao { get; private set; }

    public DateTimeOffset RegistradaEm { get; private set; }

    public Guid? RegistradaPorId { get; private set; }

    public string RegistradaPorNome { get; private set; }

    /// <summary>"COREN-SP 123456" de quem fez (vazio quando quem tirou da fila foi o próprio profissional, "feito no consultório").</summary>
    public string RegistroNoConselho { get; private set; }

    public static ExecucaoNaSala Registrar(ProcedimentoNoAtendimento procedimento, DesfechoNaSala desfecho, string? observacao, string registroNoConselho,
        Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(procedimento);
        ArgumentNullException.ThrowIfNull(autor);
        if (!procedimento.Ativo)
        {
            throw new RegraVioladaException("Este procedimento foi tirado do atendimento pelo profissional: não vai para a sala.", "procedimento");
        }

        if (!Enum.IsDefined(desfecho))
        {
            throw new RegraVioladaException("Escolha o que aconteceu: feito, não realizado ou feito no consultório.", "desfecho");
        }

        var obs = RegrasDoConsultorio.Texto(observacao, desfecho == DesfechoNaSala.NaoRealizado ? MotivoMaximo : ObservacaoMaxima, "observacao",
            desfecho == DesfechoNaSala.NaoRealizado ? "O motivo" : "A observação");
        if (desfecho == DesfechoNaSala.NaoRealizado && obs is null)
        {
            throw new RegraVioladaException("Diga por que não foi feito (por exemplo: o paciente recusou; faltou o material).", "observacao");
        }

        if (desfecho == DesfechoNaSala.Feito && string.IsNullOrWhiteSpace(registroNoConselho))
        {
            throw new RegraVioladaException("O seu cadastro de profissional está sem o registro no conselho (COREN): peça à gerência para completar.", "conselho");
        }

        return new ExecucaoNaSala
        {
            Id = Guid.NewGuid(), ProcedimentoId = procedimento.Id, AgendamentoId = procedimento.AgendamentoId, Desfecho = desfecho, Observacao = obs,
            RegistradaEm = agora, RegistradaPorId = autor.Id, RegistradaPorNome = autor.Nome, RegistroNoConselho = (registroNoConselho ?? string.Empty).Trim(),
        };
    }

    public static string Rotulo(DesfechoNaSala d) => d switch
    {
        DesfechoNaSala.Feito => "Feito na sala",
        DesfechoNaSala.NaoRealizado => "Não realizado",
        _ => "Feito no consultório",
    };
}
