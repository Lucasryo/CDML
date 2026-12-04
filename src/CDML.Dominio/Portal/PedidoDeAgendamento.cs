using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Dominio.Portal;

/// <summary>Onde está o pedido de agendamento feito pelo portal (decisão do dono, 22/11/2026).</summary>
public enum SituacaoDoPedidoDoPortal
{
    /// <summary>Enviado pelo paciente; o horário fica reservado até a clínica responder ou o prazo acabar.</summary>
    Pendente = 1,

    /// <summary>A recepção aceitou: virou o agendamento (<see cref="PedidoDeAgendamento.AgendamentoId"/>).</summary>
    Aceito = 2,

    /// <summary>A recepção recusou, com o motivo que o paciente vê.</summary>
    Recusado = 3,

    /// <summary>A recepção propôs outro horário ou profissional; o novo horário fica reservado até o paciente responder.</summary>
    Proposto = 4,

    /// <summary>Ninguém respondeu no prazo: o horário voltou a ficar livre.</summary>
    Expirado = 5,

    /// <summary>O paciente recusou a proposta da clínica.</summary>
    PropostaRecusada = 6,
}

/// <summary>
/// O pedido de agendamento do portal do paciente (dono, 22/11/2026): o paciente escolhe o tipo, o profissional, o dia e um
/// horário livre e PEDE; a recepção aceita (vira o agendamento, com a conta prevista do particular), recusa (com motivo) ou
/// propõe outro horário. Enquanto aberto, o horário fica reservado por <see cref="ExpiraEm"/> e ninguém o ocupa; passado o
/// prazo sem resposta, o pedido expira e o horário volta a ficar livre. Nunca dado clínico: só quando, com quem e o tipo.
/// </summary>
public sealed class PedidoDeAgendamento
{
    public const int MotivoMaximo = 200;
    public const int HorasDeReservaPadrao = 24;
    public const int HorasDeReservaMinimas = 1;
    public const int HorasDeReservaMaximas = 168;

    private PedidoDeAgendamento()
    {
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid de, Guid para)
    {
        if (ProfissionalId == de) ProfissionalId = para;
        if (ProfissionalPropostoId == de) ProfissionalPropostoId = para;
    }

    public TipoDeAgendamento Tipo { get; private set; }

    public DateOnly Data { get; private set; }

    public TimeOnly Inicio { get; private set; }

    public TimeOnly Fim { get; private set; }

    public SituacaoDoPedidoDoPortal Situacao { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    /// <summary>Até quando o horário (o pedido ou a proposta) fica reservado.</summary>
    public DateTimeOffset ExpiraEm { get; private set; }

    public DateTimeOffset? RespondidoEm { get; private set; }

    public string? RespondidoPorNome { get; private set; }

    /// <summary>O motivo da recusa (o paciente vê) ou o recado da proposta.</summary>
    public string? Motivo { get; private set; }

    /// <summary>O agendamento em que o pedido virou, quando aceito.</summary>
    public Guid? AgendamentoId { get; private set; }

    public Guid? ProfissionalPropostoId { get; private set; }

    public TipoDeAgendamento? TipoProposto { get; private set; }

    public DateOnly? DataProposta { get; private set; }

    public TimeOnly? InicioProposto { get; private set; }

    public TimeOnly? FimProposto { get; private set; }

    /// <summary>Esperando alguém (a recepção no Pendente, o paciente no Proposto), dentro do prazo.</summary>
    public bool Aberto(DateTimeOffset agora) => Situacao is SituacaoDoPedidoDoPortal.Pendente or SituacaoDoPedidoDoPortal.Proposto && ExpiraEm > agora;

    /// <summary>O horário reservado agora (o pedido; na proposta, o proposto); nulo quando nada está reservado.</summary>
    public (Guid ProfissionalId, DateOnly Data, TimeOnly Inicio, TimeOnly Fim)? Reserva(DateTimeOffset agora) =>
        !Aberto(agora) ? null
        : Situacao == SituacaoDoPedidoDoPortal.Proposto ? (ProfissionalPropostoId!.Value, DataProposta!.Value, InicioProposto!.Value, FimProposto!.Value)
        : (ProfissionalId, Data, Inicio, Fim);

    public static PedidoDeAgendamento Criar(Guid pacienteId, Guid profissionalId, TipoDeAgendamento tipo, DateOnly data, TimeOnly inicio, int duracaoEmMinutos,
        int horasDeReserva, string autor, DateTimeOffset agora)
    {
        if (pacienteId == Guid.Empty) throw new RegraVioladaException("Escolha o paciente.", "paciente");
        if (profissionalId == Guid.Empty) throw new RegraVioladaException("Escolha o profissional.", "profissional");
        if (!Enum.IsDefined(tipo)) throw new RegraVioladaException("Escolha o tipo de atendimento.", "tipo");
        var fim = Fim_(inicio, duracaoEmMinutos);
        return new PedidoDeAgendamento
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, ProfissionalId = profissionalId, Tipo = tipo, Data = data, Inicio = inicio, Fim = fim,
            Situacao = SituacaoDoPedidoDoPortal.Pendente, CriadoEm = agora, CriadoPorNome = string.IsNullOrWhiteSpace(autor) ? "Portal do paciente" : autor,
            ExpiraEm = agora.AddHours(HorasValidas(horasDeReserva)),
        };
    }

    /// <summary>A recepção aceitou: o pedido aponta para o agendamento criado no mesmo salvamento.</summary>
    public void Aceitar(Guid agendamentoId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ExigirAberto(SituacaoDoPedidoDoPortal.Pendente, agora);
        Responder(SituacaoDoPedidoDoPortal.Aceito, autor.Nome, agora);
        AgendamentoId = agendamentoId;
    }

    public void Recusar(string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ExigirAberto(SituacaoDoPedidoDoPortal.Pendente, agora);
        Motivo = MotivoValido(motivo, obrigatorio: true);
        Responder(SituacaoDoPedidoDoPortal.Recusado, autor.Nome, agora);
    }

    /// <summary>Outro horário ou profissional: a reserva passa para o proposto, e o prazo recomeça (agora quem responde é o paciente).</summary>
    public void Propor(Guid profissionalId, TipoDeAgendamento tipo, DateOnly data, TimeOnly inicio, int duracaoEmMinutos, string? recado, int horasDeReserva,
        Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ExigirAberto(SituacaoDoPedidoDoPortal.Pendente, agora);
        if (profissionalId == ProfissionalId && data == Data && inicio == Inicio && tipo == Tipo)
        {
            throw new RegraVioladaException("A proposta é o mesmo horário do pedido: aceite o pedido.", "inicio");
        }

        ProfissionalPropostoId = profissionalId;
        TipoProposto = tipo;
        DataProposta = data;
        InicioProposto = inicio;
        FimProposto = Fim_(inicio, duracaoEmMinutos);
        Motivo = MotivoValido(recado, obrigatorio: false);
        Responder(SituacaoDoPedidoDoPortal.Proposto, autor.Nome, agora);
        ExpiraEm = agora.AddHours(HorasValidas(horasDeReserva));
    }

    /// <summary>O paciente aceitou a proposta no portal: vira o agendamento no horário proposto.</summary>
    public void AceitarProposta(Guid agendamentoId, DateTimeOffset agora)
    {
        ExigirAberto(SituacaoDoPedidoDoPortal.Proposto, agora);
        Responder(SituacaoDoPedidoDoPortal.Aceito, "Portal do paciente", agora);
        AgendamentoId = agendamentoId;
    }

    public void RecusarProposta(DateTimeOffset agora)
    {
        ExigirAberto(SituacaoDoPedidoDoPortal.Proposto, agora);
        Responder(SituacaoDoPedidoDoPortal.PropostaRecusada, "Portal do paciente", agora);
    }

    /// <summary>O prazo acabou sem resposta: expira e solta o horário. Verdadeiro quando expirou agora (a tarefa registra a trilha).</summary>
    public bool Expirar(DateTimeOffset agora)
    {
        if (Situacao is not (SituacaoDoPedidoDoPortal.Pendente or SituacaoDoPedidoDoPortal.Proposto) || ExpiraEm > agora) return false;
        Situacao = SituacaoDoPedidoDoPortal.Expirado;
        RespondidoEm = agora;
        RespondidoPorNome = "Sistema";
        return true;
    }

    /// <summary>A palavra que o paciente lê no portal.</summary>
    public static string RotuloNoPortal(SituacaoDoPedidoDoPortal s) => s switch
    {
        SituacaoDoPedidoDoPortal.Pendente => "Aguardando a clínica confirmar",
        SituacaoDoPedidoDoPortal.Aceito => "Confirmado",
        SituacaoDoPedidoDoPortal.Recusado => "Recusado",
        SituacaoDoPedidoDoPortal.Proposto => "Nova proposta",
        SituacaoDoPedidoDoPortal.Expirado => "Expirou",
        SituacaoDoPedidoDoPortal.PropostaRecusada => "Você recusou a proposta",
        _ => s.ToString(),
    };

    /// <summary>As horas de reserva que valem: fora da faixa, o padrão (campo vazio tem padrão seguro).</summary>
    public static int HorasValidas(int horas) => horas is >= HorasDeReservaMinimas and <= HorasDeReservaMaximas ? horas : HorasDeReservaPadrao;

    /// <summary>Recusa (com a frase do estado) quando o pedido não está esperando a recepção: confira antes de marcar o horário.</summary>
    public void ConferirQueEsperaARecepcao(DateTimeOffset agora) => ExigirAberto(SituacaoDoPedidoDoPortal.Pendente, agora);

    private void ExigirAberto(SituacaoDoPedidoDoPortal esperada, DateTimeOffset agora)
    {
        if (Situacao != esperada)
        {
            throw new RegraVioladaException(Situacao switch
            {
                SituacaoDoPedidoDoPortal.Aceito => "Este pedido já foi aceito.",
                SituacaoDoPedidoDoPortal.Recusado => "Este pedido já foi recusado.",
                SituacaoDoPedidoDoPortal.Proposto => "A clínica já propôs outro horário: aguarde a resposta do paciente.",
                SituacaoDoPedidoDoPortal.Expirado => "Este pedido expirou: o horário voltou a ficar livre.",
                SituacaoDoPedidoDoPortal.PropostaRecusada => "O paciente recusou a proposta.",
                _ => "Este pedido não está aguardando resposta.",
            }, "situacao");
        }

        if (ExpiraEm <= agora) throw new RegraVioladaException("Este pedido expirou: o horário voltou a ficar livre.", "situacao");
    }

    private void Responder(SituacaoDoPedidoDoPortal nova, string quem, DateTimeOffset agora)
    {
        Situacao = nova;
        RespondidoEm = agora;
        RespondidoPorNome = quem;
    }

    private static string? MotivoValido(string? motivo, bool obrigatorio)
    {
        var m = motivo?.Trim();
        if (string.IsNullOrEmpty(m))
        {
            return obrigatorio ? throw new RegraVioladaException("Escreva o motivo, em poucas palavras: o paciente vê no portal.", "motivo") : null;
        }

        return m.Length > MotivoMaximo ? throw new RegraVioladaException($"O motivo tem até {MotivoMaximo} caracteres.", "motivo") : m;
    }

    private static TimeOnly Fim_(TimeOnly inicio, int duracaoEmMinutos)
    {
        if (duracaoEmMinutos is < 5 or > 480) throw new RegraVioladaException("A duração do horário vai de 5 a 480 minutos.", "duracao");
        var fim = inicio.AddMinutes(duracaoEmMinutos);
        return fim <= inicio ? throw new RegraVioladaException("O horário passa da meia-noite: escolha outro.", "inicio") : fim;
    }
}
