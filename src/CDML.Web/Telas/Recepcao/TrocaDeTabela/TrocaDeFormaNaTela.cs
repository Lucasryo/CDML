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

    /// <summary>A forma de agora, para a dica do campo: "Particular" ou só o nome do convênio (o sem guia vem como "Particular · Nome").</summary>
    public static string FormaDeHoje(AgendamentoNaTela a)
    {
        ArgumentNullException.ThrowIfNull(a);
        const string prefixo = "Particular · ";
        return a.Convenio is not { Length: > 0 } nome ? "Particular" : nome.StartsWith(prefixo, StringComparison.Ordinal) ? nome[prefixo.Length..] : nome;
    }
}
