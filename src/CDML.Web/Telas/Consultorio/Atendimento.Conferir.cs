using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Escrita;
using CDML.Web.Telas.Consultorio.Escrita;

namespace CDML.Web.Telas.Consultorio;

/// <summary>
/// "Conferir antes de assinar" no atendimento (v111). O componente fica FORA das abas (junto do cabeçalho), porque "Finalizar
/// atendimento" vale em qualquer aba: dentro da aba Atendimento ele era descartado ao trocar de aba e o finalizar parava calado.
/// Regra de ouro: a conferência só avisa. Sem o componente, ou com qualquer falha dela, a pessoa finaliza como sempre.
/// Arquivo à parte: a Atendimento.razor não cresce.
/// </summary>
public partial class Atendimento
{
    private ConferirAntesDeAssinar? _conferir;
    private bool _veioDeModelo;

    /// <summary>Verdadeiro: pode finalizar. Falso: a lista de avisos abriu (pop-out, em qualquer aba).</summary>
    private async Task<bool> ConferidoAsync(AtendimentoNaTela a)
    {
        _pausa?.Cancel();
        if (_conferir is not { } conferir) return true;
        try
        {
            return await conferir.PodeSeguirAsync(new TextoAConferir(TipoDoTextoConferido.Evolucao, _ev.Texto, a.Paciente, Relogio.Hoje,
                VeioDeCopiaOuModelo: _veioDeModelo || _avisoDaCopia is not null), a.Id, a.PacienteId, "evolução");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return true;
        }
    }

    /// <summary>Depois de finalizar com sucesso: a conferência que liberou entra na trilha (uma vez).</summary>
    private Task ConferenciaNaTrilhaAsync() => _conferir?.RegistrarAsync() ?? Task.CompletedTask;
}
