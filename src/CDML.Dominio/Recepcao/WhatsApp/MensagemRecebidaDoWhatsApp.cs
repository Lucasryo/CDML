using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>O que chegou do paciente: um toque num botão, um texto ou outra coisa (áudio, foto, figurinha).</summary>
public enum TipoDaMensagemRecebida
{
    Botao = 1,
    Texto = 2,
    Outro = 3
}

/// <summary>
/// Como a recepção encerrou o que o paciente mandou. O pedido de remarcar ou cancelar só se encerra mudando a agenda (cancelado,
/// remarcado) ou mantendo o horário depois de falar com o paciente; o resto (texto livre, resposta fora do esperado) se encerra
/// como lido.
/// </summary>
public enum DesfechoDoPedido
{
    /// <summary>Ainda pede a recepção (ou nunca pediu ação).</summary>
    Aberto = 0,

    /// <summary>A recepção leu e resolveu (texto livre, resposta a horário que mudou, resposta à oferta de vaga).</summary>
    Lida = 1,

    /// <summary>O horário foi cancelado (pelo pedido, ou já estava cancelado na agenda).</summary>
    HorarioCancelado = 2,

    /// <summary>O horário foi remarcado na agenda: o pedido fecha no mesmo salvamento.</summary>
    HorarioRemarcado = 3,

    /// <summary>A recepção falou com o paciente e o horário ficou como estava.</summary>
    Mantido = 4
}

/// <summary>
/// Uma mensagem que o paciente mandou à clínica pelo WhatsApp (resposta a um modelo ou texto livre). O id da Meta é único no
/// banco: a Meta reentrega o mesmo webhook (até 7 dias, pela documentação) e a segunda entrega não faz nada de novo.
/// <para>O que pede ação vira pendência da recepção (sino e Pré-atendimento › Pedidos dos pacientes). "Preciso remarcar" e
/// "Preciso cancelar" são PEDIDOS (<see cref="EhPedidoDoHorario"/>): só se encerram cancelando, remarcando ou mantendo o horário
/// (<see cref="Fechar"/>), para a agenda refletir o que foi feito. Texto livre e resposta a horário que mudou se encerram como
/// lidos (<see cref="Resolver"/>). O sistema nunca remarca nem cancela sozinho. Encerrar guarda quem, quando e como.</para>
/// <para>LGPD: o texto livre fica porque a recepção precisa ler e responder (finalidade); até 1000 caracteres; o número fica
/// inteiro só aqui, para a recepção devolver o contato de quem não está cadastrado.</para>
/// </summary>
public sealed class MensagemRecebidaDoWhatsApp
{
    public const int TextoMaximo = 1000;

    private MensagemRecebidaDoWhatsApp()
    {
        IdNaMeta = string.Empty;
        Telefone = string.Empty;
        Efeito = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>O id da mensagem recebida na Meta ("wamid…"). Único: é a idempotência das respostas.</summary>
    public string IdNaMeta { get; private set; }

    /// <summary>A nossa mensagem que o paciente respondeu (pelo contexto do botão ou da resposta), quando se sabe.</summary>
    public Guid? MensagemId { get; private set; }

    public Guid? AgendamentoId { get; private set; }

    public Guid? PacienteId { get; private set; }

    /// <summary>O número de quem mandou, só algarismos, como a Meta informou.</summary>
    public string Telefone { get; private set; }

    public TipoDaMensagemRecebida Tipo { get; private set; }

    /// <summary>O texto do botão ou do que o paciente escreveu (até 1000).</summary>
    public string? Texto { get; private set; }

    public RespostaDoPaciente Interpretacao { get; private set; }

    public DateTimeOffset RecebidaEm { get; private set; }

    /// <summary>O que o sistema fez, numa frase ("Horário confirmado pelo paciente", "Pendência para a recepção").</summary>
    public string Efeito { get; private set; }

    /// <summary>Precisa de alguém da recepção (ler, ligar, remarcar). Some do sino quando resolvida.</summary>
    public bool PedeAcao { get; private set; }

    public DateTimeOffset? ResolvidaEm { get; private set; }

    public string? ResolvidaPorNome { get; private set; }

    /// <summary>Como a recepção encerrou (aberto enquanto pede ação).</summary>
    public DesfechoDoPedido Desfecho { get; private set; }

    public bool Pendente => PedeAcao && ResolvidaEm is null;

    /// <summary>O paciente pediu para remarcar ou cancelar o horário (pelo botão): a secretária muda a agenda ou mantém.</summary>
    public bool EhPedidoDoHorario => PedeAcao && AgendamentoId is not null && Interpretacao is RespostaDoPaciente.PediuRemarcar or RespostaDoPaciente.PediuCancelar;

    public static MensagemRecebidaDoWhatsApp Registrar(string idNaMeta, string telefone, TipoDaMensagemRecebida tipo, string? texto, DateTimeOffset recebidaEm,
        MensagemDeWhatsApp? respondida, Guid? pacienteId, RespostaDoPaciente interpretacao, string efeito, bool pedeAcao)
    {
        if (string.IsNullOrWhiteSpace(idNaMeta))
        {
            throw new ArgumentException("A mensagem recebida precisa do id da Meta.", nameof(idNaMeta));
        }

        var t = texto?.Trim();
        return new MensagemRecebidaDoWhatsApp
        {
            Id = Guid.NewGuid(), IdNaMeta = idNaMeta.Trim(), Telefone = new string((telefone ?? string.Empty).Where(char.IsAsciiDigit).Take(20).ToArray()),
            Tipo = tipo, Texto = string.IsNullOrEmpty(t) ? null : t.Length > TextoMaximo ? t[..TextoMaximo] : t, RecebidaEm = recebidaEm,
            MensagemId = respondida?.Id, AgendamentoId = respondida?.AgendamentoId, PacienteId = respondida?.PacienteId ?? pacienteId,
            Interpretacao = interpretacao, Efeito = efeito.Length > 300 ? efeito[..300] : efeito, PedeAcao = pedeAcao,
        };
    }

    /// <summary>A recepção leu e resolveu. Não vale para pedido de remarcar ou cancelar: esse fecha mudando a agenda ou mantendo.</summary>
    public void Resolver(Autor autor, DateTimeOffset agora)
    {
        if (EhPedidoDoHorario)
        {
            throw new RegraVioladaException("É um pedido do paciente: cancele o horário, remarque ou mantenha depois de falar com ele.", "resolver");
        }

        Encerrar(DesfechoDoPedido.Lida, autor, agora);
    }

    /// <summary>Fecha o pedido de remarcar ou cancelar com o que foi feito na agenda (cancelado, remarcado) ou mantido.</summary>
    public void Fechar(DesfechoDoPedido desfecho, Autor autor, DateTimeOffset agora)
    {
        if (!EhPedidoDoHorario)
        {
            throw new RegraVioladaException("Esta mensagem não é um pedido de remarcar ou cancelar: marque como lida.", "resolver");
        }

        if (desfecho is not (DesfechoDoPedido.HorarioCancelado or DesfechoDoPedido.HorarioRemarcado or DesfechoDoPedido.Mantido))
        {
            throw new ArgumentOutOfRangeException(nameof(desfecho), "O pedido fecha cancelando, remarcando ou mantendo o horário.");
        }

        Encerrar(desfecho, autor, agora);
    }

    public static string Rotulo(DesfechoDoPedido d) => d switch
    {
        DesfechoDoPedido.Lida => "Lida",
        DesfechoDoPedido.HorarioCancelado => "Horário cancelado",
        DesfechoDoPedido.HorarioRemarcado => "Horário remarcado",
        DesfechoDoPedido.Mantido => "Horário mantido",
        _ => "Aberto",
    };

    private void Encerrar(DesfechoDoPedido desfecho, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!PedeAcao)
        {
            throw new RegraVioladaException("Esta mensagem não pedia ação.", "resolver");
        }

        if (ResolvidaEm is not null)
        {
            throw new RegraVioladaException($"Já resolvida por {ResolvidaPorNome}.", "resolver");
        }

        ResolvidaEm = agora;
        ResolvidaPorNome = autor.Nome;
        Desfecho = desfecho;
    }
}
