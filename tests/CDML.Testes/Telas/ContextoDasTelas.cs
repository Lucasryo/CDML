using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>Relógio parado num dia conhecido: 12/11/2026, quinta-feira, 10h em Brasília.</summary>
public sealed class RelogioParado : IRelogio
{
    public DateTimeOffset Agora { get; } = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    public DateOnly Hoje => DateOnly.FromDateTime(Agora.DateTime);
}

/// <summary>
/// O contexto de teste das telas: os mesmos registros da aplicação (AddTelas) e os serviços da
/// prévia (dados fictícios em memória), com o relógio parado. JS em modo solto: os testes não têm navegador.
/// </summary>
public class ContextoDasTelas : TestContext
{
    public ContextoDasTelas(bool previa = true)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IRelogio, RelogioParado>();
        Services.AddLogging();
        Services.AddTelas();
        if (previa) Services.AddPreviaDasTelas();
    }

    /// <summary>Espera a leitura assíncrona da tela terminar (a prévia demora um instante, como a rede).</summary>
    public static void Esperar(IRenderedFragment tela, Func<bool> condicao) => tela.WaitForAssertion(() =>
    {
        if (!condicao()) throw new TimeoutException("A tela não chegou ao estado esperado.");
    }, TimeSpan.FromSeconds(5));
}
