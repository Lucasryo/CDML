namespace CDML.Web.Telas.Consultorio;

/// <summary>
/// v120 (dono, 15/12/2026): "Devolver à espera" no atendimento aberto por engano. Só o próprio profissional, com o recurso ligado
/// (<see cref="CDML.Aplicacao.Consultorio.AtendimentoNaTela.PodeDevolverAEspera"/>). O texto digitado é gravado antes, e fica como
/// rascunho para o próximo "Atender"; o serviço recusa, com a frase do que fazer, se houver documento, receita ou achado lançado.
/// </summary>
public partial class Atendimento
{
    private bool _devolverLigado = true;

    private async Task DevolverAEsperaAsync()
    {
        if (_a is not { PodeDevolverAEspera: true } a) return;
        if (!await Dialogos.ConfirmarAsync($"Devolver {a.Paciente} à espera?",
                "O paciente volta como estava antes do Atender: na fila, se tinha chegado; marcado, se não. Você pode chamar outro, e o que já escreveu fica como rascunho. Fica registrado na trilha.",
                "Devolver à espera")) return;
        // A gravação pendente vai antes: o texto segue para a espera junto, como rascunho, sem depender do autossalvamento atrasado.
        _pausa?.Cancel();
        if (_pendente)
        {
            await SalvarEvolucaoAsync();
            if (_pendente) { Notificacoes.Erro("O texto ainda não foi gravado. Tente de novo em instantes."); return; }
        }
        var r = await Servico.DevolverAEsperaAsync(a.Id);
        if (!r.Ok) { Notificacoes.Erro(r.FraseSemCampo); return; }
        Notificacoes.Sucesso($"{a.Paciente} voltou à espera.");
        Nav.NavigateTo("consultorio");
    }
}
