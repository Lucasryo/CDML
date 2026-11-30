using System.Text;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// RDO, o relatório diário de operações (dono, 26/11/2026; Shared/CDML/caixa-simples/CONTRATO.md e CONTRATOS.md), pelo menu real
/// Análise › Relatórios, no dia e no mês. Confere: os números do resumo na ordem do contrato; as tabelas com o título exato; "Por dia"
/// só no mês; o Recebido do dia igual ao "Entrou" de Entradas e saídas do mesmo dia (uma regra só para as duas telas); as definições
/// nos avisos; e o botão de imprimir chama a impressão, com a folha em A4.
/// </summary>
public sealed partial class RdoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly string[] NumerosDoResumo =
    [
        "Atendimentos realizados", "Agendados", "Faltas", "Cancelamentos", "Encaixes", "Ocupação", "Faturado", "Recebido", "A receber",
        "Ticket médio", "Espera média",
    ];

    /// <summary>As tabelas do modelo do dono (CONTRATOS.md, c7a9ec48), como a tela desenha: a Produção por profissional em duas (Dia e Acumulado, design 3c30fd47).</summary>
    private static readonly string[] TabelasDoDia =
    [
        "Produção por tipo de atendimento", "Produção por grupo", "Recebimentos por forma", "Frequência e ocupação", "Movimento",
        "Próximos 7 dias", "Segmentação", "Origem do agendamento", "Desconto e estorno", "Produção por profissional · Dia", "Produção por profissional · Acumulado",
        "Recebimentos × antecipações", "Saídas do balcão", "A receber do período",
    ];

    [FatoDoRoteiro]
    public Task Rdo_do_dia_bate_com_as_entradas_do_dia_e_imprime_em_a4() => RodarAsync("Roteiro · RDO do dia", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");

        s.Passo("Entradas e saídas: o que entrou e o que saiu hoje no balcão");
        await Menu.IrAsync(s, "Recepção", "Caixa");
        var entrou = Ajuda.Dinheiro(await p.Locator("[data-numero=entrou]").First.InnerTextAsync());
        var saiu = Ajuda.Dinheiro(await p.Locator("[data-numero=saiu]").First.InnerTextAsync());

        await AbrirRdoAsync(s, "dia");
        await ConferirResumoETabelasAsync(p, mes: false);

        // O Recebido do RDO é TODA entrada do período (decisão do Chefe, 26/11: balcão + contas a receber + convênio), e a tela
        // Entradas e saídas é só o balcão: o RDO recebe pelo menos o que entrou no balcão, e as saídas do balcão batem exatas.
        s.Passo($"o Recebido do dia cobre o Entrou do balcão ({Ajuda.ParaDigitar(entrou)}) e as saídas do balcão batem ({Ajuda.ParaDigitar(saiu)})");
        var recebido = Ajuda.Dinheiro(await p.Locator("[data-relatorio-numero=\"Recebido\"]").First.InnerTextAsync());
        recebido.Should().BeGreaterThanOrEqualTo(entrou, "o RDO soma o balcão e as outras entradas do período");
        var saidas = Tabela(p, "Saídas do balcão");
        var totalDasSaidas = saiu == 0m ? 0m : Ajuda.Dinheiro(await saidas.Locator("tfoot, tr").Filter(new() { HasText = "Total" }).Last.InnerTextAsync());
        totalDasSaidas.Should().Be(saiu, "as saídas do RDO são as do balcão, as mesmas da tela Entradas e saídas");

        s.Passo("as definições fixas (ticket médio, faturado, ocupação) vêm no relatório");
        var texto = await p.Locator("[data-relatorio]").First.InnerTextAsync();
        texto.Should().Contain("Ticket médio").And.Contain("faturado ÷ atendimentos realizados com valor");
        texto.Should().Contain("Ocupação").And.Contain("÷ horários ofertados");

        await ImprimirAsync(s, "rdo-do-dia");
    });

    [FatoDoRoteiro]
    public Task Rdo_do_mes_tem_a_linha_por_dia_e_o_total_bate_com_o_resumo() => RodarAsync("Roteiro · RDO do mês", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await AbrirRdoAsync(s, "mes");
        await ConferirResumoETabelasAsync(p, mes: true);

        s.Passo("\"Por dia\": a linha Total soma o mesmo Recebido e os mesmos atendimentos do resumo");
        var porDia = Tabela(p, "Por dia");
        var total = porDia.Locator("tfoot tr, tr").Filter(new() { HasText = "Total" }).Last;
        var celulas = await total.Locator("td, th").AllInnerTextsAsync();
        var realizados = await p.Locator("[data-relatorio-numero=\"Atendimentos realizados\"]").First.InnerTextAsync();
        celulas.Should().Contain(c => Regex.Replace(c, @"\D", string.Empty) == Regex.Replace(realizados, @"\D", string.Empty),
            "o total de atendimentos do mês é a soma dos dias");
        var recebido = Ajuda.Dinheiro(await p.Locator("[data-relatorio-numero=\"Recebido\"]").First.InnerTextAsync());
        celulas.Should().Contain(c => c.Contains(Ajuda.ParaDigitar(recebido), StringComparison.Ordinal), "o recebido do mês é a soma dos dias");

        await ImprimirAsync(s, "rdo-do-mes");
    });

    /// <summary>Análise › Relatórios, a aba do RDO e o período (dia ou mes, o segmentado #rel-rdo-periodo da tela).</summary>
    private static async Task AbrirRdoAsync(Sessao s, string periodo)
    {
        var p = s.Pagina;
        await Menu.IrAsync(s, "Análise", "Relatórios");
        s.Passo($"aba RDO, período {periodo}");
        // A escolha do relatório são abas (Abas Seletor, nunca um <select>), e só aparecem depois que a lista de relatórios chega.
        // Antes, sem a aba ainda na tela, o robô caía num <select> antigo e pegava o primeiro da área, o do profissional (#rel-prof),
        // que não tem o RDO: timeout de 15 s (CI do #303). Espera a aba.
        var aba = p.GetByRole(AriaRole.Tab, new() { NameRegex = RdoNaAba() }).First;
        await Expect(aba).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await Ajuda.AbaAsync(aba);
        await Expect(p.Locator("[data-relatorio=\"Rdo\"]")).ToBeVisibleAsync(new() { Timeout = 20_000 });
        var botao = p.Locator($"#rel-rdo-periodo-{periodo}");
        if (await botao.CountAsync() > 0) await botao.ClickAsync();
        await s.EsperarAsync();
        await Expect(p.Locator("[data-relatorio=\"Rdo\"]")).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await s.ConferirAsync($"RDO {periodo}");
    }

    private static async Task ConferirResumoETabelasAsync(IPage p, bool mes)
    {
        var rotulos = await p.Locator("[data-relatorio-numero]").EvaluateAllAsync<string[]>("els => els.map(e => e.getAttribute('data-relatorio-numero'))");
        rotulos.Select(r => Regex.Replace(r, @"\s*\(.*\)$", string.Empty)).Should().Equal(NumerosDoResumo, "o resumo do RDO na ordem do contrato");
        // No mês (financeiro 63b34a6f) as colunas são só "Mês": a Produção por profissional não se divide (PartesDaTabela só divide Dia/Acumulado).
        var esperadas = mes
            ? TabelasDoDia.Where(t => !t.StartsWith("Produção por profissional · ", StringComparison.Ordinal)).Append("Produção por profissional")
            : TabelasDoDia;
        foreach (var t in esperadas)
        {
            await Expect(Tabela(p, t)).ToHaveCountAsync(1);
        }

        await Expect(Tabela(p, "Por dia")).ToHaveCountAsync(mes ? 1 : 0);
        (await p.Locator("[data-relatorio]").First.InnerTextAsync()).Should().NotContainAny(["NaN", "undefined", "R$ -0,00"]);
    }

    /// <summary>A tabela do relatório pelo título exato (Relatorios.razor: section[data-relatorio-tabela="título"]).</summary>
    private static ILocator Tabela(IPage p, string titulo) => p.Locator($"[data-relatorio] [data-relatorio-tabela=\"{titulo}\"]");

    /// <summary>
    /// "Imprimir em A4" abre a folha própria do RDO (/relatorios/imprimir), com os mesmos números e as mesmas tabelas da tela; o botão
    /// da folha chama a impressão do navegador; a folha sai em A4 (page.pdf com o CSS de impressão).
    /// </summary>
    private static async Task ImprimirAsync(Sessao s, string nome)
    {
        var p = s.Pagina;
        var recebido = await p.Locator("[data-relatorio-numero=\"Recebido\"]").First.InnerTextAsync();
        var tabelas = await p.Locator("[data-relatorio] [data-relatorio-tabela]").CountAsync();

        s.Passo("Imprimir em A4: a folha do RDO, com os números da tela");
        await p.Locator("[data-acao=pdf]").First.ClickAsync();
        await Expect(p).ToHaveURLAsync(new Regex("/relatorios/imprimir"), new() { Timeout = 15_000 });
        var folha = p.Locator("[data-relatorio-a4]");
        await Expect(folha).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await s.EsperarAsync();
        Ajuda.Dinheiro(await folha.Locator("[data-numero=\"Recebido\"]").First.InnerTextAsync()).Should().Be(Ajuda.Dinheiro(recebido), "a folha e a tela leem o mesmo relatório");
        (await folha.Locator("[data-tabela-da-folha]").CountAsync()).Should().Be(tabelas, "as mesmas tabelas na tela e na folha");
        await s.ConferirAsync($"folha A4 do {nome}");

        s.Passo("o botão da folha chama a impressão");
        await p.EvaluateAsync("() => { window.__impressoes = 0; window.print = () => { window.__impressoes++; }; }");
        await p.Locator("[data-acao=imprimir]").First.ClickAsync();
        await p.WaitForFunctionAsync("() => window.__impressoes >= 1", null, new() { Timeout = 10_000 });
        (await p.EvaluateAsync<int>("() => window.__impressoes")).Should().Be(1, "um clique, uma impressão");

        s.Passo($"a folha em A4 ({nome}.pdf)");
        await p.EmulateMediaAsync(new() { Media = Media.Print });
        var pdf = await p.PdfAsync(new() { Format = "A4", PrintBackground = true, PreferCSSPageSize = true });
        await p.EmulateMediaAsync(new() { Media = Media.Screen });
        MediaBox().Matches(Encoding.Latin1.GetString(pdf)).Should().NotBeEmpty("a folha do RDO é A4 (595 × 842 pt)");
        if (Environment.GetEnvironmentVariable("CDML_DOCUMENTOS_A4") is { Length: > 0 } pasta)
        {
            Directory.CreateDirectory(pasta);
            await File.WriteAllBytesAsync(Path.Combine(pasta, nome + ".pdf"), pdf);
        }
    }

    [GeneratedRegex(@"^RDO\b")]
    private static partial Regex RdoNaAba();

    [GeneratedRegex(@"/MediaBox\s*\[\s*0\s+0\s+59[45](\.\d+)?\s+84[12](\.\d+)?\s*\]")]
    private static partial Regex MediaBox();
}
