using CDML.Web.Design;
using Microsoft.JSInterop;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// O que o passo 2 ("quando") guarda fora do desenho: as listas da série e o lugar do "Convênio".
/// v114 (dono, 05/12/2026): o "Convênio" saiu do fim do passo, depois dos horários, onde pedia rolagem até num monitor grande. Em
/// duas colunas fica na da direita, logo abaixo do resumo (o valor e o "Pagamento" mudam ali mesmo); numa coluna só (celular),
/// antes dos horários. É um campo só, desenhado num lugar ou no outro: a ordem do Tab é a que se vê. Nenhuma regra mudou.
/// </summary>
public partial class FluxoPacienteNovoEAgendar
{
    private static readonly IReadOnlyList<Opcao> FrequenciasDaSerie = [new("1", "Toda semana"), new("2", "A cada duas semanas")];
    private static readonly IReadOnlyList<Opcao> FinsDaSerie = [new("vezes", "Quantas vezes"), new("data", "Até a data")];
    private static readonly DayOfWeek[] DiasDaSerieNaTela = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday];

    /// <summary>O guia está numa coluna só (abaixo de 768, como o CSS do fluxo). O navegador diz assim que a tela que hospeda o guia
    /// aparece (o guia ainda fechado) e de novo cada vez que ele abre: no passo 2 o campo já nasce no lugar certo, sem piscar. Quem vira o
    /// aparelho com o guia aberto continua com o campo à vista, no lugar de antes.</summary>
    private bool _umaColuna, _perguntarALargura = true;

    /// <summary>O profissional escolhido no campo "Profissional" ("p:id"); nulo com "Qualquer profissional" ou sem escolha.</summary>
    private Guid? ProfissionalDaEscolha => _escolha is { Length: > 2 } e && e.StartsWith("p:", StringComparison.Ordinal) && Guid.TryParse(e.AsSpan(2), out var p) ? p : null;

    /// <summary>v114: onde está o que falta para seguir (o botão travado leva até lá).</summary>
    private string? OndeFalta => Faltando is null ? null : _passo switch
    {
        1 => "[data-passo-quem]",
        2 when _convenio is null => "#fa-convenio",
        2 when _horario is null => _escolha is null ? "#fa-com" : "[data-escolha-de-horario], #fa-com",
        2 when _tipos.Count > 0 && _tipoId is null => "#fa-tipo",
        _ => "[data-passo-quando]",
    };

    private async Task PerguntarALarguraAsync()
    {
        if (!_perguntarALargura) return;
        _perguntarALargura = false;
        try
        {
            var uma = await JS.InvokeAsync<bool>("cdml.lista.emCartoes");
            if (uma == _umaColuna) return;
            _umaColuna = uma;
            StateHasChanged();
        }
        catch (JSException) { }
        catch (JSDisconnectedException) { }
        catch (InvalidOperationException) { }
        catch (TaskCanceledException) { }
    }
}
