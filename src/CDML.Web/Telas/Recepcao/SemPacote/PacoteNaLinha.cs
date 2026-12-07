using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v117 (Chefe, LQ2, 07/12/2026): com a v117 a recepção perdeu o Ajustar valor e, com ele, o único jeito de não usar o pacote. A
/// ação passa a ser da linha (Recepção do dia e pop-out da Agenda), com a permissão de agendar: "Não usar o pacote" quando um pacote
/// cobre, "Usar o pacote de novo" quando a recepção já o tirou. Uma regra, um lugar: as duas telas leem daqui.
/// </summary>
public static class PacoteNaLinha
{
    public static bool Cabe(AgendamentoNaTela a, IUsuarioAtual usuario)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(usuario);
        return a.Particular && usuario.Pode(PermissoesDaRecepcao.Agendar) && (a.Pacote is not null || a.SemPacote)
            && a.Situacao is not (SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou);
    }

    public static string Chave(AgendamentoNaTela a) => a.SemPacote ? "usar-o-pacote-de-novo" : "nao-usar-o-pacote";

    public static string Rotulo(AgendamentoNaTela a) => a.SemPacote ? "Usar o pacote de novo" : "Não usar o pacote";
}
