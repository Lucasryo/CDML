using Bunit;
using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Analise;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using CDML.Web.Moldura;
using CDML.Web.Previa;
using CDML.Web.Telas.Analise;
using CDML.Web.Telas.Faturamento;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Fat = CDML.Aplicacao.Faturamento.PermissoesDoFaturamento;
using Fin = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;

namespace CDML.Testes.Telas;

/// <summary>
/// O catálogo de movimento ligado às peças da fase 2 do faturamento (meta de receita, lotes, recurso de glosa), sobre a
/// prévia (hoje: 12/11/2026). O movimento roda no navegador; aqui se prova a marcação que ele lê, as chamadas que a tela
/// faz (e depois de quê), que duplo clique não grava duas vezes e que sem JS a tela fica no estado final.
/// </summary>
public class MovimentoDaFase2Tests : ContextoDasTelas
{
    // ───── D4 · a meta com o traço de hoje ─────

    [Fact]
    public void D4_o_cartao_da_meta_tem_a_barra_com_o_traco_de_hoje_que_vem_do_calculo()
    {
        var t = RenderComponent<Indicadores>();
        Esperar(t, () => t.FindAll("[data-meta-barra]").Count == 1);

        var medidor = t.Find("[data-meta-barra] .medidor");
        var percentual = int.Parse(t.Find("[data-meta-percentual] [data-conta]").TextContent, System.Globalization.CultureInfo.InvariantCulture);
        medidor.ClassList.Should().Contain("medidor--marca");
        medidor.QuerySelector(".medidor__parte")!.GetAttribute("style").Should().Contain($"--v: {Math.Min(100, percentual)}%");
        // 12/11/2026 (quinta): no calendário de segunda a sexta da prévia, novembro tem 21 dias úteis; 02 a 11/11 já passaram = 8.
        // 8 / 21 = 38,1 % → 38 (para baixo, como o percentual).
        medidor.QuerySelector("[data-medidor-marca]")!.GetAttribute("style").Should().Contain("--m: 38%");
        medidor.GetAttribute("aria-label").Should().Be($"{percentual} % da meta; pelo ritmo dos dias úteis, hoje deveria estar em 38 %");
        t.Find("[data-meta-percentual] [data-contagem]").Should().NotBeNull("o percentual é a Contagem: gira junto com o salvamento (D2)");
    }

    [Fact]
    public void D4_na_aba_so_a_semana_corrente_tem_o_traco_de_hoje()
    {
        var t = RenderComponent<Indicadores>();
        Esperar(t, () => t.FindAll("#aba-meta").Count == 1);
        NaFila(t, () => t.Find("#aba-meta").Click());
        var linhas = t.FindAll("[data-fatia-da-meta]");
        linhas.Select(l => l.QuerySelector("[data-medidor-marca]") is not null).Should().Equal(false, false, true, false, false, false);
        // Semana de 09 a 15/11: 09, 10 e 11/11 já passaram, de 5 dias úteis = 60 %.
        linhas[2].QuerySelector("[data-medidor-marca]")!.GetAttribute("style").Should().Contain("--m: 60%");
    }

    // ───── F1 + D2 · "Salvar meta" ─────

    [Fact]
    public async Task F1_salvar_meta_duplo_clique_grava_uma_vez_e_o_percentual_gira_com_a_acao()
    {
        var t = RenderComponent<Indicadores>();
        Esperar(t, () => t.FindAll("button[data-indicador-abre=meta]").Count == 1);
        NaFila(t, () => t.Find("button[data-indicador-abre=meta]").Click());
        NaFila(t, () => t.Find("[data-acao=definir-meta]").Click());
        Esperar(t, () => t.FindAll("#meta-valor").Count == 1);
        NaFila(t, () => t.Find("#meta-valor").Change("12.000,00"));
        NaFila(t, () => t.Find("#meta-motivo").Input("Agenda maior depois do feriado"));
        t.Find("[data-acao=salvar-meta]").GetAttribute("data-estado").Should().BeNull();

        var primeiro = t.InvokeAsync(() => t.Find("[data-acao=salvar-meta]").ClickAsync(new()));
        var segundo = t.InvokeAsync(() => t.Find("[data-acao=salvar-meta]").ClickAsync(new()));
        await primeiro;
        await segundo;
        Esperar(t, () => t.FindAll("#meta-valor").Count == 0);

        var meta = Services.GetRequiredService<MetasDaPrevia>().DoPeriodo(TipoDeMeta.Mensal, new DateOnly(2026, 11, 12));
        meta.Historico.Should().HaveCount(2, "a definição da semente e UMA alteração: duplo clique não grava duas vezes");
        JSInterop.Invocations.Count(i => i.Identifier == "cdmlAnima.listas.esperar").Should().Be(1, "o \"Meta salva\" fica um instante antes de o formulário fechar");
        Esperar(t, () => JSInterop.Invocations.Any(i => i.Identifier == "cdmlAnima.numeros.mudar"));
    }

    // ───── Lotes: F1, L4, L1, L2, D2/D3, O6, O3 ─────

    private IRenderedComponent<Auditoria> AbrirLotes()
    {
        var t = RenderComponent<Auditoria>();
        Esperar(t, () => t.FindAll(".segmentado--abas [role=tab]").Count == 2 && t.FindAll(".segmentado--abas [role=tab]")[1].TextContent.Any(char.IsAsciiDigit));
        NaFila(t, () => t.Find("#aba-lotes").Click());
        Esperar(t, () => t.FindAll("tr[data-lote]").Count > 0);
        return t;
    }

    [Fact]
    public async Task Gerar_este_com_duplo_clique_gera_um_lote_so_o_check_entra_na_linha_ela_sai_e_o_lote_novo_acende()
    {
        var t = AbrirLotes();
        var chave = t.Find("[data-sem-lote] tbody tr").GetAttribute("data-chave")!;
        t.Find("[data-sem-lote] tbody tr td[data-cascata-marca] [data-acao=gerar-um]").Should().NotBeNull();

        var primeiro = t.InvokeAsync(() => t.FindAll("[data-acao=gerar-um]")[0].ClickAsync(new()));
        var segundo = t.InvokeAsync(() => t.FindAll("[data-acao=gerar-um]")[0].ClickAsync(new()));
        ResponderSim(t);   // ato sem volta (#97): a segunda pergunta substitui a primeira; um "sim" gera um lote
        await primeiro;
        await segundo;
        Esperar(t, () => t.FindAll("tr[data-lote]").Count == 3);

        t.FindAll("tr[data-lote]").Should().HaveCount(3, "duplo clique não gera dois lotes");
        var cascata = JSInterop.Invocations.Where(i => i.Identifier == "cdmlAnima.listas.cascata").ToList();
        cascata.Should().ContainSingle();
        cascata[0].Arguments[1].Should().Be($"tr[data-chave=\"{chave}\"]", "o ✓ entra só na linha que entrou no lote");
        var sair = JSInterop.Invocations.Single(i => i.Identifier == "cdmlAnima.listas.sair");
        ((string[])sair.Arguments[1]!).Should().Equal(chave);
        var novo = t.FindAll("tr[data-lote]")[0].GetAttribute("data-chave");
        JSInterop.Invocations.Where(i => i.Identifier == "cdmlAnima.listas.entrar").Select(i => ((string[])i.Arguments[1]!).Single()).Should().Contain(novo);
        JSInterop.Invocations.Should().Contain(i => i.Identifier == "cdmlAnima.numeros.mudar", "os números do topo giram com a geração");
        t.Find("[data-numero=sem-lote] [data-conta]").TextContent.Should().Be("2");
        t.FindAll("[data-acao=gerar-um][data-estado]").Should().BeEmpty("o \"feito\" sai quando a geração termina");
    }

    [Fact]
    public void O6_o_menu_do_lote_tem_as_acoes_da_tela_e_cancelar_separado_abre_a_confirmacao()
    {
        var t = AbrirLotes();
        var linha = t.Find("tr[data-lote-situacao=gerado]");
        NaFila(t, () => linha.QuerySelector("[data-menu-da-linha]")!.Click());
        t.FindAll("[role=menu] [role=menuitem]").Select(i => i.TextContent).Should().Equal("Baixar o XML", "Registrar entrega", "Ver as guias", "Cancelar lote…");
        t.Find("[data-item-do-menu=cancelar-lote]").HasAttribute("data-sem-volta").Should().BeTrue();

        NaFila(t, () => t.Find("[data-item-do-menu=cancelar-lote]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=cancelar-lote] #lote-motivo").Count == 1);
        t.FindAll("[role=menu]").Should().BeEmpty();

        // O lote entregue não se cancela nem recebe entrega: o menu só tem o que a tela já permite.
        NaFila(t, () => t.Find("[data-acao=confirmar-cancelamento]").ParentElement!.QuerySelector("button")!.Click());
        NaFila(t, () => t.Find("tr[data-lote-situacao=entregue] [data-menu-da-linha]").Click());
        t.FindAll("[role=menu] [role=menuitem]").Select(i => i.TextContent).Should().Equal("Baixar o XML", "Ver as guias");
    }

    [Fact]
    public void O6_a_acao_do_menu_redesenha_a_tela_em_Contas_a_pagar_recusar_abre_a_confirmacao()
    {
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("pagar?situacao=aprovacao");
        var t = RenderComponent<CDML.Web.Telas.Financeiro.ContasAPagar>();
        Esperar(t, () => t.FindAll("tbody tr [data-menu-da-linha]").Count > 0);
        NaFila(t, () => t.Find("tbody tr [data-menu-da-linha]").Click());
        NaFila(t, () => t.Find("[data-item-do-menu=recusar]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=recusar]").Count == 1);
    }

    [Fact]
    public void O3_sem_CNES_o_bloqueio_e_a_faixa_que_pede_acao()
    {
        var banco = Services.GetRequiredService<BancoDaPrevia>();
        banco.Clinica = banco.Clinica with { Cnes = null };
        var t = AbrirLotes();
        var faixa = t.Find(".faixa-acao[data-mov=faixa]");
        faixa.QuerySelector("[data-impedimento]").Should().NotBeNull();
        faixa.QuerySelector("[data-acao=abrir-dados-da-clinica]")!.GetAttribute("href").Should().Be("configuracao/integracoes?aba=clinica");
    }

    // ───── F1 · o passo do recurso ─────

    [Fact]
    public async Task F1_o_passo_do_recurso_vira_o_resultado_e_o_botao_feito_nao_grava_de_novo()
    {
        var espera = JSInterop.SetupVoid("cdmlAnima.listas.esperar", _ => true);   // segura o "feito" na tela
        var t = RenderComponent<Glosas>();
        Esperar(t, () => t.FindAll("tr[data-glosa=recurso]").Count > 0);
        NaFila(t, () => t.FindAll("tr[data-glosa=recurso]")[0].Click());
        Esperar(t, () => t.FindAll("[data-detalhe-grande] .flutua__pe [data-acao=preparar]").Count == 1);
        NaFila(t, () => t.Find("[data-detalhe-grande] .flutua__pe [data-acao=preparar]").Click());
        Esperar(t, () => t.FindAll("#rec-justificativa").Count == 1);
        NaFila(t, () => t.Find("#rec-justificativa").Input("Procedimento autorizado conforme senha."));
        var notificacoes = Services.GetRequiredService<CDML.Web.Design.Notificacoes>();

        var clique = t.InvokeAsync(() => t.Find("[data-acao=confirmar-passo]").ClickAsync(new()));
        Esperar(t, () => t.Find("[data-acao=confirmar-passo]").GetAttribute("data-estado") == "feito");
        var botao = t.Find("[data-acao=confirmar-passo]");
        botao.TextContent.Trim().Should().Be("Recurso preparado");
        botao.HasAttribute("disabled").Should().BeTrue();
        await t.InvokeAsync(() => t.Find("[data-acao=confirmar-passo]").ClickAsync(new()));   // o segundo clique cai no "feito"

        espera.SetVoidResult();
        await clique;
        Esperar(t, () => t.FindAll("#rec-justificativa").Count == 0);
        notificacoes.Itens.Count(n => n.Texto.StartsWith("Recurso preparado", StringComparison.Ordinal)).Should().Be(1, "duplo clique não grava duas vezes");
    }

    // ───── O selo de situação da guia: toda situação tem tinta (o defeito era "Glosada · em recurso" sem estilo) ─────

    [Fact]
    public void Toda_situacao_da_guia_tem_o_selo_em_tinta_leve_por_token()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "CDML.sln"))) raiz = raiz.Parent;
        var css = File.ReadAllText(Path.Combine(raiz!.FullName, "src", "CDML.Web", "wwwroot", "css", "faturamento.css"));
        foreach (var s in Enum.GetValues<CDML.Dominio.Faturamento.SituacaoDaGuia>())
        {
            var nome = s.ToString().ToLowerInvariant();   // o mesmo valor de Guias.Situacao (e do endereço ?situacao=)
            css.Should().MatchRegex($@"\.chip\[data-situacao=""{nome}""\] \{{ background: var\(--chip-guia-[a-z]+-fundo\); +color: var\(--chip-guia-[a-z]+-texto\); \}}", $"a situação {s} tem selo próprio");
        }
    }

    // ───── O1 · a central de avisos ─────

    [Fact]
    public async Task O1_a_central_traz_a_meta_que_falta_so_para_quem_define_e_os_lotes_aguardando_entrega_sem_repetir_a_meta_da_fila()
    {
        var fila = new PainelDoFinanceiro(false, new(0, 0, null, 0, 0, 0, null, 0, 0), null,
        [
            new("erro", "Vencidas", "2 contas a receber vencidas", 100m, "Cobrar", "receber?situacao=vencido", 2),
            new("atencao", "Meta", "Novembro sem meta de receita.", null, "Definir meta", "indicadores?definir=mensal", 1, "Novembro sem meta de receita", "Meta mensal"),
        ], new(0, 0, 0, [0, 0], [0, 0], 0, 0, 0), []);
        var falta = new MetaQueFalta(TipoDeMeta.Mensal, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));
        var lotes = new LotesFixos(new ResumoDosLotes(3, 370.30m, 1, 0, 2, 245m));

        AvisosSobreAsLeituras Central(params string[] pode) => new(new PainelFixo(fila), new ContagensFixas(new Dictionary<string, int>()), new Pessoa(pode), new RelogioParado(),
            NullLogger<AvisosSobreAsLeituras>.Instance, new MetasFixas(falta), lotes);

        var gestora = await Central(Fin.Ver, Fat.Ver, PermissoesDaAnalise.DefinirMeta).LerAsync();
        gestora.Itens.Select(a => a.Chave).Should().Equal("fila:receber?situacao=vencido:2 contas a receber vencidas", "meta:Mensal:2026-11-01", "lotes:aguardando");
        gestora.Itens.Count(a => a.Href == "indicadores?definir=mensal").Should().Be(1, "a meta da fila do Início não repete a da fonte própria");
        var meta = gestora.Itens.Single(a => a.Chave.StartsWith("meta:", StringComparison.Ordinal));
        (meta.Titulo, meta.Apoio, meta.Tom).Should().Be(("Novembro sem meta de receita", "Meta mensal, de 01/11 a 30/11", "atencao"));
        var aguardando = gestora.Itens.Single(a => a.Chave == "lotes:aguardando");
        (aguardando.Titulo, aguardando.Href, aguardando.Quantidade).Should().Be(("2 lotes gerados aguardando entrega", AvisosSobreAsLeituras.PortaDosLotes, 2));
        aguardando.Apoio.Should().Contain("245,00").And.EndWith("entregue no portal e registre a entrega");

        var semDefinir = await Central(Fin.Ver, Fat.Ver).LerAsync();
        semDefinir.Itens.Should().NotContain(a => a.Href.StartsWith("indicadores", StringComparison.Ordinal), "quem não define a meta não recebe o aviso dela");

        var soFaturamento = await Central(Fat.Ver, PermissoesDaAnalise.DefinirMeta).LerAsync();
        soFaturamento.Itens.Select(a => a.Chave).Should().Equal("meta:Mensal:2026-11-01", "lotes:aguardando");

        var soFinanceiro = await Central(Fin.Ver).LerAsync();
        soFinanceiro.Itens.Should().NotContain(a => a.Chave == "lotes:aguardando", "lotes pedem o faturamento");
    }

    // ───────── fakes ─────────

    private sealed class Pessoa(params string[] pode) : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Pessoa Fictícia";
        public bool Pode(string permissao) => pode.Contains(permissao);
    }

    private sealed class PainelFixo(PainelDoFinanceiro p) : IPainelFinanceiro
    {
        public Task<PainelDoFinanceiro> LerAsync(int ano, int mes, CancellationToken ct = default) => Task.FromResult(p);
    }

    private sealed class ContagensFixas(IReadOnlyDictionary<string, int> c) : IContagensDoMenu
    {
        public Task<IReadOnlyDictionary<string, int>> LerAsync(CancellationToken ct = default) => Task.FromResult(c);
    }

    private sealed class MetasFixas(params MetaQueFalta[] faltam) : IIndicadoresNaTela
    {
        public Task<IReadOnlyList<MetaQueFalta>> MetasQueFaltamAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<MetaQueFalta>>(faltam);
        public Task<IndicadoresNaTela> LerAsync(PeriodoDaAnalise periodo, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<MetaDoPeriodo> MetaParaDefinirAsync(TipoDeMeta tipo, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ResultadoDaAcao> DefinirMetaAsync(TipoDeMeta tipo, decimal? valor, string? motivo, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class LotesFixos(ResumoDosLotes resumo) : ILotesNaTela
    {
        public Task<PainelDosLotes> LerAsync(CancellationToken ct = default) => Task.FromResult(new PainelDosLotes(null, [], [], resumo));
        public Task<DetalheDoLote?> DetalharAsync(Guid loteId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ArquivoGerado?> ArquivoAsync(Guid loteId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ResultadoDaGeracaoDeLotes> GerarAsync(IReadOnlyList<PedidoDeLote> pedidos, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ResultadoDaAcao> RegistrarEntregaAsync(Guid loteId, DateOnly? data, string? protocolo, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ResultadoDaAcao> CancelarAsync(Guid loteId, string? motivo, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
