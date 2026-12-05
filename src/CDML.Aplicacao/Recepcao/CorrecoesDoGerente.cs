using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>O que o gerente corrige num atendimento, sempre com motivo (v111).</summary>
public enum TipoDeCorrecao
{
    /// <summary>A chegada registrada por engano, fora dos 5 minutos da recepção ou já chamada.</summary>
    DesfazerChegada = 1,

    /// <summary>A falta de um dia que já passou (a de hoje, a recepção desfaz).</summary>
    DesfazerFalta = 2,

    /// <summary>O atendimento aconteceu, mas foi registrado no papel ou em outro sistema.</summary>
    AtendidoForaDoSistema = 3,

    /// <summary>Convênio ↔ particular depois da chegada, enquanto não há guia criada nem recebimento que conflite.</summary>
    TrocarConvenio = 4,

    /// <summary>v112: o "atendido" marcado por engano, enquanto o profissional não finalizou com a evolução nem há guia criada.</summary>
    DesfazerAtendido = 5,

    /// <summary>v112: o cancelado por engano; o horário volta se ainda estiver livre e não tiver passado.</summary>
    DesfazerCancelamento = 6,

    /// <summary>v112: a última remarcação, de quem ainda está marcado; volta ao horário anterior se estiver livre e não tiver passado.</summary>
    DesfazerRemarcacao = 7,
}

/// <param name="ConvenioId">Só na troca: o convênio novo; nulo é particular.</param>
public sealed record CorrecaoDoGerente(TipoDeCorrecao Tipo, Guid AgendamentoId, string? Motivo, Guid? ConvenioId = null);

/// <summary>O dia de um profissional marcado como atendido fora do sistema: quantos entraram e os que recusaram, com a frase.</summary>
public sealed record DiaCorrigido(int Marcados, IReadOnlyList<string> Recusas);

/// <summary>
/// v111 (dono, 04/12/2026: "o que faltou no dia a dia"; ontem foi preciso fazer pelo servidor): as correções que a recepção não
/// faz e o gerente faz, com motivo e trilha. A regra de QUAIS cabem em cada linha mora aqui: a tela só desenha.
/// </summary>
public static class CorrecoesDoGerenteNaLinha
{
    public static IReadOnlyList<TipoDeCorrecao> Possiveis(SituacaoDoAgendamento situacao, DateOnly data, DateOnly hoje, bool guiaCriada, bool semHorario, bool remarcado = false)
    {
        var lista = new List<TipoDeCorrecao>();
        if (situacao == SituacaoDoAgendamento.Chegou && !semHorario) lista.Add(TipoDeCorrecao.DesfazerChegada);
        if (situacao == SituacaoDoAgendamento.Faltou && data < hoje) lista.Add(TipoDeCorrecao.DesfazerFalta);
        var naClinica = situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento;
        if (data <= hoje && (naClinica || situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado)) lista.Add(TipoDeCorrecao.AtendidoForaDoSistema);
        // v114: trocar convênio ou particular saiu daqui: é a ação "Trocar particular ou convênio" da linha, em qualquer situação viva (uma porta só).
        if (!guiaCriada && situacao == SituacaoDoAgendamento.Atendido) lista.Add(TipoDeCorrecao.DesfazerAtendido);
        if (situacao == SituacaoDoAgendamento.Cancelado && data >= hoje && !semHorario) lista.Add(TipoDeCorrecao.DesfazerCancelamento);
        if (remarcado && !semHorario && situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado) lista.Add(TipoDeCorrecao.DesfazerRemarcacao);
        return lista;
    }

    /// <summary>v114: a permissão de cada correção (a antiga Recepcao.CorrigirAtendimento foi separada em quatro).</summary>
    public static string Permissao(TipoDeCorrecao tipo) => tipo switch
    {
        TipoDeCorrecao.AtendidoForaDoSistema => PermissoesDaRecepcao.MarcarAtendidoForaDoSistema,
        TipoDeCorrecao.DesfazerAtendido => PermissoesDaRecepcao.DesfazerAtendido,
        TipoDeCorrecao.TrocarConvenio => PermissoesDaRecepcao.TrocarFormaDoAtendimento,
        _ => PermissoesDaRecepcao.CorrigirSituacao,
    };

    /// <summary>As quatro permissões de correção: quem tem alguma vê "Corrigir atendimento…".</summary>
    public static readonly IReadOnlyList<string> Permissoes =
    [
        PermissoesDaRecepcao.CorrigirSituacao, PermissoesDaRecepcao.MarcarAtendidoForaDoSistema, PermissoesDaRecepcao.DesfazerAtendido,
        PermissoesDaRecepcao.TrocarFormaDoAtendimento,
    ];

    public static string Rotulo(TipoDeCorrecao tipo) => tipo switch
    {
        TipoDeCorrecao.DesfazerChegada => "Desfazer a chegada",
        TipoDeCorrecao.DesfazerFalta => "Desfazer a falta",
        TipoDeCorrecao.AtendidoForaDoSistema => "Marcar como atendido fora do sistema",
        TipoDeCorrecao.DesfazerAtendido => "Desfazer o atendido",
        TipoDeCorrecao.DesfazerCancelamento => "Desfazer o cancelamento",
        TipoDeCorrecao.DesfazerRemarcacao => "Desfazer a remarcação",
        _ => "Trocar convênio ou particular",
    };

    /// <summary>O que acontece, numa frase, antes de confirmar.</summary>
    public static string OQueAcontece(TipoDeCorrecao tipo) => tipo switch
    {
        TipoDeCorrecao.DesfazerChegada => "O horário volta a marcado (ou confirmado). O recebimento, se houve, continua: o estorno é no caixa.",
        TipoDeCorrecao.DesfazerFalta => "A falta sai e o horário volta a marcado (ou confirmado). A conta que a falta cancelou volta.",
        TipoDeCorrecao.DesfazerAtendido => "O paciente volta para a sala de espera (chegou), ou a marcado se nunca chegou. A conta e o recebimento ficam; a sessão de pacote que este atendido gastou volta para o pacote; o direito a retorno deste atendimento sai. Com a evolução finalizada pelo profissional, não se desfaz.",
        TipoDeCorrecao.DesfazerRemarcacao => "O paciente volta ao dia, à hora e ao profissional de antes da última remarcação, se o horário ainda estiver livre, sem bloqueio e não tiver passado. A presença precisa ser confirmada de novo.",
        TipoDeCorrecao.DesfazerCancelamento => "O horário volta a marcado (ou confirmado) se ainda estiver livre e sem bloqueio, e a conta que o cancelamento cancelou volta como estava. Se alguém ocupou o horário, nada muda.",
        TipoDeCorrecao.AtendidoForaDoSistema => "Fica como atendido, com o que o atendido faz: sessão do pacote, retorno devido e guia do convênio para o faturamento.",
        _ => "A conta se alinha: no convênio, a conta do particular sem pagamento sai; no particular, a conta entra pelo preço da tabela.",
    };
}
