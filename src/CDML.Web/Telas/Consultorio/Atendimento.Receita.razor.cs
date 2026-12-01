using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace CDML.Web.Telas.Consultorio;

/// <summary>
/// M1 (teste de uso do Médico, 01/12/2026): a receita com item sem posologia ("Dipirona 500 mg comprimido — ") nem chega à pergunta
/// de emitir: o erro vai para a lista de medicamentos e o foco também. A regra é a do domínio (Prescricao.FaltaPosologia), a mesma
/// que o motor confere ao emitir; aqui ela só avisa antes, sem ir ao banco.
/// </summary>
public partial class Atendimento
{
    private ElementReference _campoDosItens;

    private async Task<bool> FaltaPosologiaAsync()
    {
        if (Prescricao.FaltaPosologia(Itens()) is not { } falta)
        {
            return false;
        }

        _rReceita = ResultadoDaAcao.Recusado(falta, new Dictionary<string, string> { ["Itens"] = falta });
        _itensMudou = false;
        StateHasChanged();
        await Task.Yield();
        try
        {
            await _campoDosItens.FocusAsync();
        }
        catch (JSException) { }
        catch (JSDisconnectedException) { }
        catch (InvalidOperationException) { }   // pré-renderização ou teste sem navegador

        return true;
    }
}
