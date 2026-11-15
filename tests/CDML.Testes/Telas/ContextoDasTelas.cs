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
        // Os avisos de sucesso só saem quando o teste avança o relógio (RelogioDeTeste), nunca pelo tempo que a máquina leva.
        Services.AddScoped(_ => new CDML.Web.Design.Notificacoes(new RelogioDeTeste()));
        Services.AddTelas();
        if (previa) Services.AddPreviaDasTelas();
    }

    /// <summary>
    /// Espera a leitura assíncrona da tela terminar (a prévia demora um instante, como a rede) e só volta com a fila do
    /// renderizador livre. A condição passa DENTRO do redesenho, na linha de execução do renderizador, que ainda está
    /// terminando o lote (redesenho dos botões, foco, o resto da continuação). Sem a barreira, o teste acorda com a fila
    /// ocupada: o próximo evento entra na fila em vez de rodar na hora, e a leitura seguinte vê a tela de antes dele
    /// (ou o evento chega a um manipulador que o redesenho trocou). Em máquina lenta isso acontece; aqui, quase nunca.
    /// </summary>
    public static void Esperar(IRenderedFragment tela, Func<bool> condicao)
    {
        tela.WaitForAssertion(() =>
        {
            if (!condicao()) throw new TimeoutException("A tela não chegou ao estado esperado.");
        }, TimeSpan.FromSeconds(5));
        NaFila(tela, () => { });
    }

    /// <summary>
    /// Acha o elemento e dispara o evento num passo só, dentro da fila do renderizador (a saída que o bUnit recomenda):
    /// nenhum redesenho entra entre o achar e o disparar, e o evento não fica esperando atrás de um redesenho em curso.
    /// Quando volta, o efeito SÍNCRONO do manipulador já está na tela; o que depende de serviço ainda pede Esperar.
    /// É para evento disparado com leitura da tela em andamento (a contagem do menu, uma lista que recarrega).
    /// </summary>
    public static void NaFila(IRenderedFragment tela, Action acao)
    {
        ArgumentNullException.ThrowIfNull(tela);
        tela.InvokeAsync(acao).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Escolhe uma opção num chip da frase (MenuDeChip): abre, espera a opção existir, clica e espera o menu fechar.
    /// O menu só fecha depois de a tela terminar o que a escolha dispara (preencher pelo cadastro, gravar, conferir):
    /// quem chama já encontra o resultado. O manipulador de cada opção é recriado a cada redesenho, por isso o clique
    /// acha e dispara dentro da fila. Não serve para a opção que mantém o menu aberto ("escolher data…").
    /// </summary>
    public static void EscolherNoChip(IRenderedFragment tela, string id, string rotulo)
    {
        ArgumentNullException.ThrowIfNull(tela);
        NaFila(tela, () => tela.Find($"#{id}").Click());
        Esperar(tela, () => tela.FindAll($"[id^={id}-op-]").Any(o => o.TextContent.Contains(rotulo, StringComparison.Ordinal)));
        NaFila(tela, () => tela.FindAll($"[id^={id}-op-]").First(o => o.TextContent.Contains(rotulo, StringComparison.Ordinal)).Click());
        Esperar(tela, () => tela.FindAll($"[id^={id}-op-]").Count == 0);
    }
}
