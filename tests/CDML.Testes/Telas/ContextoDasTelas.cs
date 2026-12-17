using FluentAssertions;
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
    /// <summary>
    /// O tempo de toda espera, a do <see cref="Esperar"/> e as do bUnit (WaitForElement, WaitForState, WaitForAssertion sem prazo).
    /// O bUnit espera 1 s por padrão: no CI carregado, a tela que lê dois ou três serviços da prévia (120 ms cada, mais a fila)
    /// passa disso e o teste cai sem defeito nenhum (v96.1, Boleto_com_linha_errada com a latência esticada).
    /// v120 (lição 111): 15 s. O Painel lê cinco serviços em fila (~600 ms) e, com a parte recepcao-e-telas cheia, um teste dele
    /// passou dos 5 s com um redesenho só. A espera é pelo estado: tela pronta sai na hora; o prazo só pesa quando o teste cai.
    /// </summary>
    public static readonly TimeSpan Prazo = TimeSpan.FromSeconds(15);

    static ContextoDasTelas() => DefaultWaitTimeout = Prazo;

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
    /// "Ver como" Profissional na prévia (a médica fictícia, ligada ao id fixo): quem atende. O Master da prévia vê o consultório de
    /// todos e, como no sistema real, não chama nem atende (D042). Chame no construtor das telas que atendem.
    /// </summary>
    protected void VerComoProfissional() =>
        Services.GetRequiredService<CDML.Web.Previa.VerComoNaPrevia>().Escolher(CDML.Web.Previa.UsuarioDaPrevia.IdFixo, "profissional").Should().BeTrue();

    /// <summary>Volta ao Master da prévia (vê tudo, inclusive a recepção e o financeiro da ficha).</summary>
    protected void VerComoMaster() =>
        Services.GetRequiredService<CDML.Web.Previa.VerComoNaPrevia>().Escolher(CDML.Web.Previa.UsuarioDaPrevia.IdFixo, "master").Should().BeTrue();

    private List<string>? _perguntas;

    /// <summary>
    /// Responde "sim" a toda confirmação de ato sem volta (Dialogos) deste teste e devolve os títulos perguntados, na ordem.
    /// Para o teste que quer o ato gravado; quem testa a pergunta em si usa a CamadaDeDialogos. Chame depois de registrar os serviços.
    /// </summary>
    protected IReadOnlyList<string> ResponderSimATudo()
    {
        if (_perguntas is not null) return _perguntas;
        var dialogos = Services.GetRequiredService<CDML.Web.Design.Dialogos>();
        var perguntas = _perguntas = [];
        dialogos.Mudou += () =>
        {
            if (dialogos.Atual is not { } p) return;
            perguntas.Add(p.Titulo);
            dialogos.Responder(true);
        };
        return perguntas;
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
        }, Prazo);
        NaFila(tela, () => { });
    }

    /// <summary>
    /// Acha o elemento e dispara o evento num passo só, dentro da fila do renderizador (a saída que o bUnit recomenda):
    /// nenhum redesenho entra entre o achar e o disparar, e o evento não fica esperando atrás de um redesenho em curso.
    /// Quando volta, o efeito SÍNCRONO do manipulador já está na tela; o que depende de serviço ainda pede Esperar.
    /// É para evento disparado com leitura da tela em andamento (a contagem do menu, uma lista que recarrega).
    /// </summary>
    /// <summary>Responde "sim" à pergunta de um ato sem volta (Dialogos, padrão de UX §5), como a pessoa no botão de perigo.</summary>
    protected void ResponderSim(IRenderedFragment tela)
    {
        var dialogos = Services.GetRequiredService<CDML.Web.Design.Dialogos>();
        Esperar(tela, () => dialogos.Atual is not null);
        dialogos.Atual!.Perigo.Should().BeTrue("ato sem volta pergunta como perigo");
        NaFila(tela, () => dialogos.Responder(true));
    }

    public static void NaFila(IRenderedFragment tela, Action acao)
    {
        ArgumentNullException.ThrowIfNull(tela);
        tela.InvokeAsync(acao).GetAwaiter().GetResult();
    }

    /// <summary>
    /// A lista mostra 10 por página (docs/design-system/listas.md): passa pelas páginas, na ordem, e devolve o que
    /// <paramref name="ler"/> acha em cada uma. Serve à lista recortada na tela e à paginada no banco (espera a página
    /// nova chegar). Deixa a lista na última página lida.
    /// </summary>
    public static List<T> DeTodasAsPaginas<T>(IRenderedFragment tela, Func<IRenderedFragment, IEnumerable<T>> ler, Func<List<T>, bool>? basta = null)
    {
        ArgumentNullException.ThrowIfNull(tela);
        ArgumentNullException.ThrowIfNull(ler);
        var achados = new List<T>();
        var paginas = tela.FindAll("[data-pagina]").Select(b => int.Parse(b.TextContent, System.Globalization.CultureInfo.InvariantCulture)).DefaultIfEmpty(1).Max();
        for (var p = 1; p <= paginas; p++)
        {
            var numero = p.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (Texto(tela, ".paginacao [aria-current=page]") is { } atual && atual != numero)
            {
                IrParaAPagina(tela, p);
            }

            achados.AddRange(ler(tela));
            if (basta?.Invoke(achados) == true) break;
        }

        return achados;
    }

    private static string? Texto(IRenderedFragment tela, string seletor)
    {
        var achados = tela.FindAll(seletor);
        return achados.Count > 0 ? achados[0].TextContent : null;
    }

    /// <summary>Quantos itens a lista tem ao todo (o "de N" do pé da lista); sem pé, as linhas desenhadas.</summary>
    public static int TotalDaLista(IRenderedFragment tela, string linhas = "tr[data-linha]")
    {
        ArgumentNullException.ThrowIfNull(tela);
        var pe = Texto(tela, "[data-pagina-contagem]");
        var de = pe?.LastIndexOf(" de ", StringComparison.Ordinal) ?? -1;
        return de >= 0 ? int.Parse(pe![(de + 4)..], System.Globalization.CultureInfo.InvariantCulture) : tela.FindAll(linhas).Count;
    }

    /// <summary>Clica no número da página (vai à primeira, à última ou a uma vizinha, se o número não está à vista) e espera.</summary>
    public static void IrParaAPagina(IRenderedFragment tela, int pagina)
    {
        ArgumentNullException.ThrowIfNull(tela);
        var numero = pagina.ToString(System.Globalization.CultureInfo.InvariantCulture);
        for (var passos = 0; passos < 50 && Texto(tela, ".paginacao [aria-current=page]") != numero; passos++)
        {
            NaFila(tela, () =>
            {
                var botoes = tela.FindAll($"[data-pagina='{numero}']");
                if (botoes.Count > 0) botoes[0].Click();
                else tela.Find("[data-pagina-proxima]").Click();
            });
            Esperar(tela, () => tela.FindAll(".paginacao [aria-current=page]").Count == 1);
        }

        Esperar(tela, () => tela.Find(".paginacao [aria-current=page]").TextContent == numero);
    }

    /// <summary>O primeiro elemento da lista (em qualquer página) que atende à condição; a lista fica na página dele.</summary>
    public static AngleSharp.Dom.IElement NaLista(IRenderedFragment tela, string seletor, Func<AngleSharp.Dom.IElement, bool> condicao)
    {
        ArgumentNullException.ThrowIfNull(tela);
        if (tela.FindAll(seletor).FirstOrDefault(condicao) is { } aqui) return aqui;
        DeTodasAsPaginas(tela, t => t.FindAll(seletor).Where(condicao).Select(_ => true), achou => achou.Count > 0);
        return tela.FindAll(seletor).First(condicao);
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

    /// <summary>
    /// v114: quem veio por convênio da última vez já vem com ele sugerido no "Vai por". O teste que conta a história do particular
    /// escolhe "Particular" à vista, como a recepção faria (botões lado a lado ou lista, conforme o número de opções).
    /// </summary>
    public static void IrPorParticular(IRenderedFragment tela, string id)
    {
        ArgumentNullException.ThrowIfNull(tela);
        Esperar(tela, () => tela.FindAll($"#{id}").Count == 1);
        if (tela.Find($"#{id}").GetAttribute("data-valor") == "particular") return;
        if (tela.Find($"#{id}").GetAttribute("data-vai-por") == "lado-a-lado") NaFila(tela, () => tela.FindAll($"#{id} [role=radio]")[0].Click());
        else EscolherNoChip(tela, id, "Particular");
        Esperar(tela, () => tela.Find($"#{id}").GetAttribute("data-valor") == "particular");
    }
}
