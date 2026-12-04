using System.Diagnostics;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace CDML.Web.Situacao;

/// <summary>
/// v113: conta as sessões do Blazor abertas e mede quanto o servidor leva para responder a cada ação (clique, digitação, troca
/// de tela), por tela. Um por sessão. Enquanto a ação roda, deixa a tela em <see cref="Medidores.TelaAgora"/>, para o erro que
/// acontecer nela ser contado na tela certa. Medir nunca pode derrubar a ação: a tela desconhecida vira "/".
/// </summary>
public sealed class CircuitoMedido(NavigationManager navegacao) : CircuitHandler
{
    private bool _aberto;

    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        _aberto = true;
        Medidores.Sessoes.Add(1);
        return Task.CompletedTask;
    }

    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        if (_aberto)
        {
            _aberto = false;
            Medidores.Sessoes.Add(-1);
        }

        return Task.CompletedTask;
    }

    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext, Task> next) => async contexto =>
    {
        var tela = TelaAberta();
        Medidores.TelaAgora.Value = tela;
        var inicio = Stopwatch.GetTimestamp();
        try
        {
            await next(contexto);
        }
        finally
        {
            Medidores.TempoDaTela.Record(Stopwatch.GetElapsedTime(inicio).TotalMilliseconds, new KeyValuePair<string, object?>("tela", tela));
        }
    };

    private string TelaAberta()
    {
        try
        {
            return Medidores.TelaDe(navegacao.Uri);
        }
        catch (InvalidOperationException)
        {
            return "/";   // a navegação ainda não foi iniciada nesta sessão
        }
    }
}
