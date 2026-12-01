using Microsoft.AspNetCore.Components.Server.Circuits;

namespace CDML.Web.Ligacoes;

/// <summary>
/// v98-2, item 4 (revisão da Qualidade do 4f51ddab): avisa quando o circuito RECONECTA (a rede caiu e voltou, ou a troca de cor do
/// servidor). Nesse meio-tempo, avisos da agenda podem ter se perdido: quem ouve relê. Um por circuito.
/// </summary>
public sealed class ConexaoDoCircuito : CircuitHandler
{
    private bool _conectou;

    public event Action? Reconectou;

    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        if (_conectou) Reconectou?.Invoke();
        _conectou = true;
        return Task.CompletedTask;
    }
}
