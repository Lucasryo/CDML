using Microsoft.AspNetCore.Components.Forms;

namespace CDML.Web.Design;

/// <summary>
/// O campo de arquivo que só aceita a escolha depois de ligado (Qualidade, rodada v88). O InputFile do Blazor só ouve o "change"
/// depois que o JavaScript dele roda (OnAfterRender); antes disso, na página pré-renderizada ou logo depois de a aba abrir, o
/// arquivo escolhido se perdia em silêncio: nada gravado, nenhuma mensagem. Este campo nasce desligado (disabled) e, quando o
/// Blazor termina de ligá-lo, liga-se e marca <c>data-pronto</c> (os robôs esperam por ele).
/// </summary>
public sealed class CampoDeArquivo : InputFile
{
    private IDictionary<string, object>? _doChamador;
    private bool _pronto;

    /// <summary>Verdadeiro depois que o Blazor ligou o campo no navegador.</summary>
    public bool Pronto => _pronto;

    protected override void OnParametersSet()
    {
        base.OnParametersSet();
        _doChamador = AdditionalAttributes;
        Aplicar();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);
        if (firstRender)
        {
            _pronto = true;
            Aplicar();
            StateHasChanged();
        }
    }

    private void Aplicar()
    {
        var atributos = _doChamador is null ? new Dictionary<string, object>(StringComparer.Ordinal) : new Dictionary<string, object>(_doChamador, StringComparer.Ordinal);
        if (_pronto) atributos["data-pronto"] = "true";
        else atributos["disabled"] = true;
        AdditionalAttributes = atributos;
    }
}
