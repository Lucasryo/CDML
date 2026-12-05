using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v114 (dono, 05/12/2026): "Trocar forma: particular ou convênio", uma ação só na linha da Recepção do dia e no detalhe da Agenda,
/// em qualquer situação viva. A regra é do motor (ServicoDoAtendimento.TrocarFormaAsync); aqui, o rótulo e quando a ação aparece.
/// </summary>
public static class TrocaDeFormaNaTela
{
    public const string Chave = "trocar-forma-do-atendimento";
    public const string Acao = "Trocar forma: particular ou convênio";

    /// <summary>Marcado, confirmado, na recepção, em atendimento ou atendido, e sem guia criada (com guia, segue o faturamento).</summary>
    public static bool Cabe(AgendamentoNaTela a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return a.Guia != GuiaDoAtendimento.Enviada && (a.Aberto || a.Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido);
    }

    /// <summary>Antes da chegada é ato comum; depois, pede o motivo (fica na trilha).</summary>
    public static bool PedeMotivo(AgendamentoNaTela a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return !a.Aberto;
    }

    public const string Ajuda = "A conta acompanha: vai ao preço da tabela escolhida (particular ou a do convênio sem guia); no convênio com guia, sai do balcão. " +
        "O que já foi recebido não muda sozinho: a tela diz quanto falta receber ou quanto devolver.";
}
