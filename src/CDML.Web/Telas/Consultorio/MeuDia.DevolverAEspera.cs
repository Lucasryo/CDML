using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;

namespace CDML.Web.Telas.Consultorio;

/// <summary>
/// v120 (dono, 15/12/2026): "Abriu por engano? Devolver à espera" no destaque e no "Mais" da linha em atendimento. Só o próprio
/// profissional, com o recurso ligado e nada pendurado no atendimento (a fila diz, <see cref="LinhaDaFilaDoConsultorio.PodeDevolverAEspera"/>);
/// o serviço confere de novo na hora. O texto escrito fica como rascunho para o próximo "Atender".
/// </summary>
public partial class MeuDia
{
    private bool _devolverLigado = true;

    private bool Devolve(LinhaDaFilaDoConsultorio l) =>
        _devolverLigado && Assina && l is { DoUsuario: true, Situacao: SituacaoDoAtendimentoClinico.EmAtendimento, PodeDevolverAEspera: true, AtendimentoId: not null };

    /// <summary>B22 com o atalho: o outro atendimento aberto por engano se destrava sem finalizar.</summary>
    private string FraseDoB22(LinhaDaFilaDoConsultorio emAtendimento) =>
        $"Finalize o atendimento de {emAtendimento.Paciente} antes."
        + (Devolve(emAtendimento) ? " Abriu por engano? Devolva à espera, no destaque acima." : string.Empty);

    private async Task DevolverAEsperaAsync(LinhaDaFilaDoConsultorio l)
    {
        if (l.AtendimentoId is not { } id) return;
        if (!await Dialogos.ConfirmarAsync($"Devolver {l.Paciente} à espera?",
                "O paciente volta como estava antes do Atender: na fila, se tinha chegado; marcado, se não. Você pode chamar outro, e o que já escreveu fica como rascunho. Fica registrado na trilha.",
                "Devolver à espera")) return;
        var r = await Servico.DevolverAEsperaAsync(id);
        if (r.Ok) Notificacoes.Sucesso($"{l.Paciente} voltou à espera.");
        else Notificacoes.Erro(r.FraseSemCampo);
        await CarregarAsync();
    }
}
