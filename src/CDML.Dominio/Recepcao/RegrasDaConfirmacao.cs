namespace CDML.Dominio.Recepcao;

/// <summary>
/// Em que pé está a confirmação de um horário, como o selo do WhatsApp mostra. A confirmação é só pelo WhatsApp
/// (decisão do dono, 15/11/2026: a clínica não liga para confirmar). A ordem é a da lista: primeiro o que pede a secretária
/// (os pedidos), depois o que não chegou ao paciente, depois quem ainda pode responder, por fim o resolvido.
/// </summary>
public enum EstadoDaConfirmacao
{
    /// <summary>O paciente tocou em "Preciso cancelar" e a secretária ainda não agiu: o horário continua marcado.</summary>
    PediuCancelar = 1,

    /// <summary>O paciente tocou em "Preciso remarcar" e a secretária ainda não agiu: o horário continua marcado.</summary>
    PediuRemarcar = 2,

    /// <summary>Não se sabe se a mensagem saiu (a Meta não respondeu a tempo). O sistema não reenvia sozinho.</summary>
    NaoSei = 3,

    /// <summary>A Meta recusou ou avisou que não entregou (o motivo fica guardado).</summary>
    NaoEnviada = 4,

    /// <summary>O paciente não autorizou contato por WhatsApp na ficha.</summary>
    SemConsentimento = 5,

    /// <summary>Não há celular brasileiro válido na ficha.</summary>
    SemCelular = 6,

    /// <summary>O envio estava ligado e a mensagem deste horário não saiu até a hora limite (não sai mais).</summary>
    NaoSaiu = 7,

    /// <summary>O envio pelo WhatsApp está desligado: ninguém recebe (a situação até a clínica cadastrar o número na Meta).</summary>
    EnvioDesligado = 8,

    /// <summary>Homologação: o pedido foi gravado em arquivo; nada chegou ao paciente.</summary>
    SoEmArquivo = 9,

    /// <summary>A mensagem saiu (enviada, entregue ou lida) e o paciente ainda não respondeu.</summary>
    SemResposta = 10,

    /// <summary>O paciente pediu para remarcar ou cancelar; a recepção falou com ele e manteve o horário (não é confirmação).</summary>
    Mantido = 11,

    /// <summary>A mensagem ainda vai sair (no dia útil anterior, a partir da hora escolhida).</summary>
    VaiSair = 12,

    /// <summary>Confirmado: pelo paciente (WhatsApp) ou pela recepção (no balcão, ao atender a ligação dele).</summary>
    Confirmado = 13,

    /// <summary>Cancelado (pelo pedido do paciente ou pela clínica).</summary>
    Cancelado = 14,

    /// <summary>Faltou: fora da confirmação.</summary>
    ForaDaFila = 15,

    /// <summary>
    /// Chegou, está em atendimento ou foi atendido (D7, teste de uso de 01/12/2026): a presença está confirmada e conta como
    /// confirmada na rodada, como no progresso do dia. Antes caía em "Já passou", mesmo antes do horário.
    /// </summary>
    Chegou = 16
}

/// <summary>Os grupos dos números do topo e dos filtros da lista.</summary>
public enum GrupoDaConfirmacao
{
    Pedido = 1,
    NaoRecebeu = 2,
    Aguardando = 3,
    Confirmado = 4,
    Encerrado = 5
}

/// <summary>O que a lista precisa saber de um horário para dizer em que pé está a confirmação dele.</summary>
/// <param name="Mensagem">A situação da mensagem de confirmação deste horário (nula: não houve mensagem para o horário atual).</param>
/// <param name="PedidoAberto">O pedido do paciente que ainda espera a secretária (remarcar ou cancelar); <see cref="RespostaDoPaciente.Nenhuma"/> se não há.</param>
/// <param name="SemWhatsApp">Por que o horário não recebe (consentimento, celular), pela <see cref="RegraDaConfirmacaoPorWhatsApp"/>.</param>
/// <param name="EnvioLigado">A clínica ligou a confirmação automática e o servidor envia (não está desligado).</param>
/// <param name="AindaVaiSair">O envio deste horário ainda está por vir (antes da hora limite do dia útil anterior).</param>
/// <param name="Respondeu">O que o paciente tocou na mensagem deste horário (a primeira resposta), para dizer "mantido" depois do pedido.</param>
public sealed record HorarioNaConfirmacao(
    SituacaoDoAgendamento Situacao,
    SituacaoDaMensagem? Mensagem,
    RespostaDoPaciente PedidoAberto,
    MotivoSemWhatsApp SemWhatsApp,
    bool EnvioLigado,
    bool AindaVaiSair,
    RespostaDoPaciente Respondeu = RespostaDoPaciente.Nenhuma);

/// <summary>
/// As regras da tela de confirmações, num lugar só: o estado de cada horário, o grupo (números do topo), o rótulo, o tom e a
/// frase do que aquilo quer dizer. A tela só desenha. A verdade vem antes de tudo: "enviada" não é "confirmada", "não sei" não é
/// "não enviada", e com o envio desligado nada finge confirmação.
/// </summary>
public static class RegrasDaConfirmacao
{
    public static EstadoDaConfirmacao Estado(HorarioNaConfirmacao h)
    {
        ArgumentNullException.ThrowIfNull(h);
        switch (h.Situacao)
        {
            case SituacaoDoAgendamento.Cancelado:
                return EstadoDaConfirmacao.Cancelado;
            case SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado:
                break;
            case SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido:
                return EstadoDaConfirmacao.Chegou;
            default:
                return EstadoDaConfirmacao.ForaDaFila;
        }

        // O pedido aberto vem primeiro: mesmo confirmado antes, o paciente pediu outra coisa depois.
        if (h.PedidoAberto == RespostaDoPaciente.PediuCancelar)
        {
            return EstadoDaConfirmacao.PediuCancelar;
        }

        if (h.PedidoAberto == RespostaDoPaciente.PediuRemarcar)
        {
            return EstadoDaConfirmacao.PediuRemarcar;
        }

        if (h.Situacao == SituacaoDoAgendamento.Confirmado)
        {
            return EstadoDaConfirmacao.Confirmado;
        }

        if (h.Respondeu is RespostaDoPaciente.PediuRemarcar or RespostaDoPaciente.PediuCancelar)
        {
            return EstadoDaConfirmacao.Mantido; // pediu, a recepção resolveu e o horário ficou (o pedido não está mais aberto)
        }

        return h.Mensagem switch
        {
            SituacaoDaMensagem.Enviada or SituacaoDaMensagem.Entregue or SituacaoDaMensagem.Lida => EstadoDaConfirmacao.SemResposta,
            SituacaoDaMensagem.Falhou => EstadoDaConfirmacao.NaoEnviada,
            SituacaoDaMensagem.SemConfirmacao or SituacaoDaMensagem.Preparada => EstadoDaConfirmacao.NaoSei,
            SituacaoDaMensagem.GravadaEmArquivo => EstadoDaConfirmacao.SoEmArquivo,
            _ when h.SemWhatsApp == MotivoSemWhatsApp.SemConsentimento => EstadoDaConfirmacao.SemConsentimento,
            _ when h.SemWhatsApp == MotivoSemWhatsApp.SemCelular => EstadoDaConfirmacao.SemCelular,
            _ when !h.EnvioLigado => EstadoDaConfirmacao.EnvioDesligado,
            _ when h.AindaVaiSair => EstadoDaConfirmacao.VaiSair,
            _ => EstadoDaConfirmacao.NaoSaiu,
        };
    }

    public static GrupoDaConfirmacao Grupo(EstadoDaConfirmacao e) => e switch
    {
        EstadoDaConfirmacao.PediuCancelar or EstadoDaConfirmacao.PediuRemarcar => GrupoDaConfirmacao.Pedido,
        EstadoDaConfirmacao.SemResposta or EstadoDaConfirmacao.VaiSair or EstadoDaConfirmacao.Mantido => GrupoDaConfirmacao.Aguardando,
        EstadoDaConfirmacao.Confirmado or EstadoDaConfirmacao.Chegou => GrupoDaConfirmacao.Confirmado,
        EstadoDaConfirmacao.Cancelado or EstadoDaConfirmacao.ForaDaFila => GrupoDaConfirmacao.Encerrado,
        _ => GrupoDaConfirmacao.NaoRecebeu,
    };

    /// <summary>Confirmados (e quem já chegou) de quantos: o progresso do dia ("32 de 40 confirmados"). Cancelado não conta.</summary>
    public static (int Confirmados, int Total) Progresso(IEnumerable<SituacaoDoAgendamento> situacoes)
    {
        ArgumentNullException.ThrowIfNull(situacoes);
        var validos = situacoes.Where(s => s != SituacaoDoAgendamento.Cancelado).ToList();
        return (validos.Count(s => s != SituacaoDoAgendamento.Agendado), validos.Count);
    }

    public static string Rotulo(EstadoDaConfirmacao e) => e switch
    {
        EstadoDaConfirmacao.PediuCancelar => "Pediu para cancelar",
        EstadoDaConfirmacao.PediuRemarcar => "Pediu para remarcar",
        EstadoDaConfirmacao.NaoSei => "Envio sem confirmação",
        EstadoDaConfirmacao.NaoEnviada => "Não enviada",
        EstadoDaConfirmacao.SemConsentimento => "Sem consentimento",
        EstadoDaConfirmacao.SemCelular => "Sem celular",
        EstadoDaConfirmacao.NaoSaiu => "Não saiu a tempo",
        EstadoDaConfirmacao.EnvioDesligado => "Envio desligado",
        EstadoDaConfirmacao.SoEmArquivo => "Só em arquivo",
        EstadoDaConfirmacao.SemResposta => "Sem resposta",
        EstadoDaConfirmacao.Mantido => "Mantido pela recepção",
        EstadoDaConfirmacao.VaiSair => "Vai sair",
        EstadoDaConfirmacao.Confirmado => "Confirmado",
        EstadoDaConfirmacao.Cancelado => "Cancelado",
        EstadoDaConfirmacao.Chegou => "Chegou",
        _ => "Já passou",
    };

    public static string Tom(EstadoDaConfirmacao e) => e switch
    {
        EstadoDaConfirmacao.PediuCancelar or EstadoDaConfirmacao.PediuRemarcar => "atencao",
        EstadoDaConfirmacao.NaoSei or EstadoDaConfirmacao.NaoEnviada => "erro",
        EstadoDaConfirmacao.Confirmado or EstadoDaConfirmacao.Chegou => "sucesso",
        EstadoDaConfirmacao.VaiSair => "info",
        _ => string.Empty,
    };

    /// <summary>O que o estado quer dizer e o que (se algo) a secretária faz. Nunca manda ligar para confirmar.</summary>
    public static string Explicacao(EstadoDaConfirmacao e) => e switch
    {
        EstadoDaConfirmacao.PediuCancelar => "O paciente pediu pelo WhatsApp para cancelar. O horário continua marcado até você cancelar (a vaga volta para a agenda) ou falar com ele e manter.",
        EstadoDaConfirmacao.PediuRemarcar => "O paciente pediu pelo WhatsApp para remarcar. O horário continua marcado até você remarcar na agenda ou falar com ele e manter.",
        EstadoDaConfirmacao.NaoSei => "Não deu para saber se a mensagem saiu (a Meta não respondeu a tempo). O sistema não manda de novo para o paciente não receber duas. Se a Meta contar depois, o estado muda sozinho.",
        EstadoDaConfirmacao.NaoEnviada => "A Meta não entregou a mensagem (o motivo está abaixo). Confira o celular na ficha.",
        EstadoDaConfirmacao.SemConsentimento => "O paciente não autorizou receber mensagens pelo WhatsApp. Pergunte quando ele vier ou ligar e marque na ficha: a partir daí ele recebe.",
        EstadoDaConfirmacao.SemCelular => "Não há celular válido na ficha. Peça um celular com DDD quando ele vier ou ligar.",
        EstadoDaConfirmacao.NaoSaiu => "A mensagem deste horário não saiu até as 20h do dia anterior e não sai mais. O horário continua marcado.",
        EstadoDaConfirmacao.EnvioDesligado => "O envio pelo WhatsApp está desligado: nenhuma mensagem sai. O horário continua marcado; ninguém confirma sozinho.",
        EstadoDaConfirmacao.SoEmArquivo => "Homologação: o pedido foi gravado num arquivo e nada chegou ao paciente.",
        EstadoDaConfirmacao.SemResposta => "A mensagem saiu e o paciente ainda não respondeu. Sem resposta, o horário continua marcado.",
        EstadoDaConfirmacao.Mantido => "O paciente pediu para remarcar ou cancelar; a recepção falou com ele e manteve o horário. Não é confirmação de presença.",
        EstadoDaConfirmacao.VaiSair => "A mensagem sai no dia útil anterior, a partir da hora que a clínica escolheu.",
        EstadoDaConfirmacao.Confirmado => "Presença confirmada.",
        EstadoDaConfirmacao.Cancelado => "Horário cancelado.",
        EstadoDaConfirmacao.Chegou => "O paciente já chegou: a presença está confirmada.",
        _ => "O dia do horário já chegou: fora da confirmação.",
    };

    /// <summary>
    /// O que falta na ficha (CPF, nascimento, um celular e a autorização para receber mensagens pelo WhatsApp). Sem celular e sem
    /// consentimento, o paciente não recebe a confirmação: a ligação recebida e a ficha pedem na mesma conversa.
    /// </summary>
    public static IReadOnlyList<string> ACompletar(bool temCpf, bool temNascimento, string? telefone, string? outroTelefone, bool consenteWhatsApp)
    {
        var faltam = new List<string>();
        if (!temCpf)
        {
            faltam.Add("CPF");
        }

        if (!temNascimento)
        {
            faltam.Add("data de nascimento");
        }

        var celular = TelefoneCelular.EhCelular(telefone) || TelefoneCelular.EhCelular(outroTelefone);
        if (!celular)
        {
            faltam.Add("um celular");
        }

        if (!consenteWhatsApp)
        {
            faltam.Add("se aceita receber a confirmação pelo WhatsApp");
        }

        return faltam;
    }
}
