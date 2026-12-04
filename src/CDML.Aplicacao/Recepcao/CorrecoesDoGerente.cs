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
    public static IReadOnlyList<TipoDeCorrecao> Possiveis(SituacaoDoAgendamento situacao, DateOnly data, DateOnly hoje, bool guiaCriada, bool semHorario)
    {
        var lista = new List<TipoDeCorrecao>();
        if (situacao == SituacaoDoAgendamento.Chegou && !semHorario) lista.Add(TipoDeCorrecao.DesfazerChegada);
        if (situacao == SituacaoDoAgendamento.Faltou && data < hoje) lista.Add(TipoDeCorrecao.DesfazerFalta);
        var naClinica = situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento;
        if (data <= hoje && (naClinica || situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado)) lista.Add(TipoDeCorrecao.AtendidoForaDoSistema);
        if (!guiaCriada && (naClinica || situacao == SituacaoDoAgendamento.Atendido)) lista.Add(TipoDeCorrecao.TrocarConvenio);
        return lista;
    }

    public static string Rotulo(TipoDeCorrecao tipo) => tipo switch
    {
        TipoDeCorrecao.DesfazerChegada => "Desfazer a chegada",
        TipoDeCorrecao.DesfazerFalta => "Desfazer a falta",
        TipoDeCorrecao.AtendidoForaDoSistema => "Marcar atendido (feito fora do sistema)",
        _ => "Trocar convênio ou particular",
    };

    /// <summary>O que acontece, numa frase, antes de confirmar.</summary>
    public static string OQueAcontece(TipoDeCorrecao tipo) => tipo switch
    {
        TipoDeCorrecao.DesfazerChegada => "O horário volta a marcado (ou confirmado). O recebimento, se houve, continua: o estorno é no caixa.",
        TipoDeCorrecao.DesfazerFalta => "A falta sai e o horário volta a marcado (ou confirmado). A conta que a falta cancelou volta.",
        TipoDeCorrecao.AtendidoForaDoSistema => "Fica como atendido, com o que o atendido faz: sessão do pacote, retorno devido e guia do convênio para o faturamento.",
        _ => "A conta se alinha: no convênio, a conta do particular sem pagamento sai; no particular, a conta entra pelo preço da tabela.",
    };
}
