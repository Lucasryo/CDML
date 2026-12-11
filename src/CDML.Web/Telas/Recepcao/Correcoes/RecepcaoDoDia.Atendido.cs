using CDML.Aplicacao.Recepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v118 (A3, "errei, e agora?"): o "Marcar atendido" é um clique; marcado na pessoa errada, desfaz-se no mesmo dia. O aviso do feito
/// traz "Desfazer" (sem pergunta: é logo após o clique); depois, a linha de hoje tem "Desfazer o atendido", com a pergunta. As frases
/// em AtendidoDesfeitoNaTela; a regra no motor. Arquivo à parte: a RecepcaoDoDia.razor não cresce.
/// </summary>
public partial class RecepcaoDoDia
{
    private Task MarcarAtendidoAsync(AgendamentoNaTela a, string? feito) =>
        AgirAsync(a, () => Servico.MarcarAtendidoAsync(a.AgendamentoId), feito, "atendidos", desfazer: () => DesfazerAtendidoAsync(a, perguntar: false));

    private async Task DesfazerAtendidoAsync(AgendamentoNaTela a, bool perguntar)
    {
        if (perguntar && !await Dialogos.ConfirmarAsync(AtendidoDesfeitoNaTela.Pergunta(a), AtendidoDesfeitoNaTela.Explicacao(a), AtendidoDesfeitoNaTela.Acao)) return;
        await AgirAsync(a, () => Servico.DesfazerAtendidoNoDiaAsync(a.AgendamentoId), null, null, AtendidoDesfeitoNaTela.NaLinha(a), "A volta do paciente");
    }
}
