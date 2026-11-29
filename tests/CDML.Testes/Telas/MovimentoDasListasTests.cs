using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Faturamento;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Movimento das listas, do painel ao lado e da confirmação (catálogo: L1–L4, P2, F1–F3). O movimento em si roda no
/// navegador (cdml-anima-listas.js); aqui se prova a marcação que ele lê, as chamadas que a tela faz e QUANDO faz
/// (só depois de o servidor confirmar), e que sem JS a tela fica no estado final.
/// </summary>
public class MovimentoDasListasTests : ContextoDasTelas
{
    // ───── F1 · o botão vira a resposta ─────

    [Fact]
    public async Task F1_gravando_mostra_o_arco_e_o_rotulo_de_gravacao_e_duplo_clique_lanca_uma_vez()
    {
        var cliques = 0;
        var trava = new TaskCompletionSource();
        var botao = RenderComponent<Botao>(p => p
            .Add(x => x.Tipo, "principal")
            .Add(x => x.RotuloAoGravar, "Baixando…")
            .Add(x => x.OnClick, EventCallback.Factory.Create(this, async () => { cliques++; await trava.Task; }))
            .AddChildContent("Baixar guia"));

        botao.Find("button").HasAttribute("data-estado").Should().BeFalse("parado, o botão não tem estado de movimento");
        var primeiro = botao.Find("button").ClickAsync(new());
        var segundo = botao.Find("button").ClickAsync(new());   // o duplo clique chega ao manipulador, mesmo com o botão desabilitado

        var b = botao.Find("button");
        b.GetAttribute("data-estado").Should().Be("gravando");
        b.GetAttribute("aria-disabled").Should().Be("true");
        b.QuerySelector(".girando").Should().NotBeNull("o arco gira SÓ enquanto a tarefa roda");
        b.TextContent.Trim().Should().Be("Baixando…");

        trava.SetResult();
        await primeiro;
        await segundo;
        cliques.Should().Be(1, "duplo clique não lança duas vezes");
        botao.Find("button").HasAttribute("data-estado").Should().BeFalse();
        botao.FindAll(".girando").Should().BeEmpty("o arco para quando a tarefa para");
        botao.Find("button").TextContent.Trim().Should().Be("Baixar guia");
    }

    [Fact]
    public void F1_feito_mostra_o_check_e_o_resultado_e_nao_aceita_clique()
    {
        var cliques = 0;
        var botao = RenderComponent<Botao>(p => p
            .Add(x => x.Tipo, "principal")
            .Add(x => x.Feito, "Baixada")
            .Add(x => x.OnClick, EventCallback.Factory.Create(this, () => cliques++))
            .AddChildContent("Baixar guia"));

        var b = botao.Find("button");
        b.GetAttribute("data-estado").Should().Be("feito");
        b.HasAttribute("disabled").Should().BeTrue();
        b.QuerySelector("svg.botao__check path[pathLength='1']").Should().NotBeNull("o ✓ se desenha pelo CSS, 160 ms");
        b.TextContent.Trim().Should().Be("Baixada");
        b.Click();
        cliques.Should().Be(0, "feito não aceita clique");

        botao.SetParametersAndRender(p => p.Add(x => x.Feito, (string?)null));
        botao.Find("button").HasAttribute("data-estado").Should().BeFalse("o painel trocou de registro: o botão volta ao normal");
        botao.Find("button").TextContent.Trim().Should().Be("Baixar guia");
    }

    [Fact]
    public void F1_quem_pergunta_antes_de_gravar_nao_diz_que_esta_gravando()
    {
        // Um mês sem pendência (o botão só pergunta quando o mês pode fechar, B18).
        Services.AddScoped<CDML.Web.Contratos.IFechamentoDoMes>(sp => Espia.De(ActivatorUtilities.CreateInstance<CDML.Web.Previa.FechamentoDaPrevia>(sp) as CDML.Web.Contratos.IFechamentoDoMes,
            nameof(CDML.Web.Contratos.IFechamentoDoMes.LerAsync), _ => { },
            a => Task.FromResult(new CDML.Web.Contratos.FechamentoDoMes((int)a[0]!, (int)a[1]!, CDML.Web.Contratos.EstadoDoMes.Aberto,
                [new CDML.Web.Contratos.ItemDoFechamento("Nada impede o fechamento do mês", true, null, null)], null, null, []))));
        var t = RenderComponent<TelaDoFechamento>();
        Esperar(t, () => t.FindAll("[data-acao=fechar-mes]").Count == 1);
        var camada = RenderComponent<CamadaDeDialogos>();
        t.Find("[data-acao=fechar-mes]").Click();
        camada.WaitForElement("[data-sim]");

        var b = t.Find("[data-acao=fechar-mes]");
        b.GetAttribute("data-estado").Should().BeNull("enquanto a confirmação pergunta, nada está sendo gravado");
        b.TextContent.Should().NotContain("Fechando");
        t.FindAll("[data-acao=fechar-mes] .girando").Should().BeEmpty();
    }

    // ───── L3, F2 · marcação que a camada de movimento lê ─────

    [Fact]
    public void L3_e_F2_selo_e_frase_de_erro_levam_a_marca_do_movimento()
    {
        RenderComponent<Selo>(p => p.Add(x => x.Texto, "Pronta para registrar").Add(x => x.Tipo, "info"))
            .Find("span.selo").HasAttribute("data-selo").Should().BeTrue();

        var campo = RenderComponent<CampoTexto>(p => p.Add(x => x.Rotulo, "Senha").Add(x => x.Id, "c-senha").Add(x => x.Erro, "Informe a senha do portal."));
        var erro = campo.Find("p.erro-msg");
        erro.HasAttribute("data-erro-campo").Should().BeTrue();
        erro.Id.Should().Be("c-senha-erro");
        campo.Find("input").GetAttribute("aria-describedby").Should().Be("c-senha-erro");

        campo.SetParametersAndRender(p => p.Add(x => x.Erro, (string?)null));
        campo.FindAll("[data-erro-campo]").Should().BeEmpty("sem JS, a frase some na hora; com JS, fecha por altura");
    }

    // ───── TabelaExtrato: L1, L2 e P2 ─────

    private IRenderedComponent<TabelaExtrato<string>> Tabela(IReadOnlyList<string> itens, bool painel = false) =>
        RenderComponent<TabelaExtrato<string>>(p =>
        {
            p.Add(x => x.Itens, itens).Add(x => x.Chave, s => s).Add(x => x.Legenda, "Letras")
             .Add(x => x.Cabecalho, b => b.AddMarkupContent(0, "<th>Letra</th>"))
             .Add(x => x.Linha, s => b => b.AddMarkupContent(0, $"<td>{s}</td>"));
            if (painel) p.Add(x => x.Detalhe, s => b => b.AddMarkupContent(0, $"<p>{s}</p>"));
        });

    [Fact]
    public void L1_a_linha_resolvida_que_sai_da_lista_sai_com_movimento_e_o_filtro_nao_anima()
    {
        var t = Tabela(["a", "b", "c"]);

        t.SetParametersAndRender(p => p.Add(x => x.Itens, new List<string> { "a", "c" }));
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "cdmlAnima.listas.sair", "trocar o filtro não é resolver");

        t.SetParametersAndRender(p => p.Add(x => x.Itens, new List<string> { "a", "c" }).Add(x => x.Resolvido, "c"));
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "cdmlAnima.listas.sair", "o resolvido continua na lista: não sai");

        t.SetParametersAndRender(p => p.Add(x => x.Itens, new List<string> { "c" }).Add(x => x.Resolvido, "a"));
        var sair = JSInterop.VerifyInvoke("cdmlAnima.listas.sair");
        ((string[])sair.Arguments[1]!).Should().Equal("a");
        t.FindAll("tr[data-chave]").Select(r => r.GetAttribute("data-chave")).Should().Equal(["c"], "depois do movimento, a tabela se redesenha sem a linha");

        t.SetParametersAndRender(p => p.Add(x => x.Itens, new List<string>()).Add(x => x.Resolvido, "a"));
        JSInterop.Invocations.Count(i => i.Identifier == "cdmlAnima.listas.sair").Should().Be(1, "o mesmo resolvido anima uma vez só");
    }

    [Fact]
    public void L2_as_novas_entram_acesas_uma_vez()
    {
        var t = Tabela(["a"]);
        var novas = new List<object> { "b" };
        t.SetParametersAndRender(p => p.Add(x => x.Itens, new List<string> { "a", "b" }).Add(x => x.Novas, novas));
        ((string[])JSInterop.VerifyInvoke("cdmlAnima.listas.entrar").Arguments[1]!).Should().Equal("b");

        t.SetParametersAndRender(p => p.Add(x => x.Itens, new List<string> { "a", "b" }).Add(x => x.Novas, novas));
        JSInterop.Invocations.Count(i => i.Identifier == "cdmlAnima.listas.entrar").Should().Be(1);
    }

    [Fact]
    public void P2_o_painel_ao_lado_marca_a_troca_e_cada_registro_tem_o_seu_conteudo()
    {
        var t = Tabela(["a", "b"], painel: true);
        t.Find(".grade--lado").HasAttribute("data-painel-troca").Should().BeTrue();
        t.FindAll("tr[data-chave]")[1].Click();
        t.Find("aside.detalhe [data-detalhe]").GetAttribute("data-detalhe").Should().Be("b");
        Tabela(["a"]).FindAll("[data-painel-troca]").Should().BeEmpty("sem painel ao lado, não há troca");
    }

    // ───── Guias: F1, L1, P2 ─────

    [Fact]
    public void Guias_baixa_vira_Baixada_no_botao_e_a_guia_sai_das_prontas_depois_do_servidor()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("faturamento/guias?situacao=pronta");
        var t = RenderComponent<Guias>();
        Esperar(t, () => t.FindAll("li[data-guia]").Count == 5);
        t.Find(".guias__corpo").HasAttribute("data-painel-troca").Should().BeTrue();
        var linha = t.FindAll("li[data-guia]").Single(l => l.GetAttribute("data-guia-numero") == "153");
        var id = linha.GetAttribute("data-guia")!;
        linha.QuerySelector(".titulo__nome")!.Click();
        Esperar(t, () => t.FindAll("[data-campo-baixa] input").Count == 1);
        t.Find("[data-detalhe]").GetAttribute("data-detalhe").Should().Be(id);

        var marcar = JSInterop.SetupVoid("cdmlFaturamento.marcarCampo", _ => true);
        t.Find("[data-campo-baixa] input").Input("4820140021");
        Esperar(t, () => t.Find("[data-campo-baixa]").GetAttribute("data-estado") == "colado");
        t.Find("[data-acao=confirmar-baixa]").Click();
        ResponderSim(t);

        // O servidor confirmou: o botão vira a resposta enquanto o ✓ do campo se desenha; nada saiu ainda.
        Esperar(t, () => t.FindAll("[data-acao=confirmar-baixa][data-estado=feito]").Count == 1);
        t.Find("[data-acao=confirmar-baixa]").TextContent.Trim().Should().Be("Registrada");
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "cdmlAnima.listas.sair");
        marcar.SetVoidResult();

        // L1: a guia baixada saiu do filtro das prontas, com movimento, e o painel dela fecha
        Esperar(t, () => t.FindAll("li[data-guia]").Count == 4);
        ((string[])JSInterop.VerifyInvoke("cdmlAnima.listas.sair").Arguments[1]!).Should().Equal(id);
        t.FindAll("[data-detalhe]").Should().BeEmpty();
    }

    // ───── Conciliação: F3 e L1 ─────

    [Fact]
    public void Conciliacao_confirmar_encaixa_o_par_e_ele_sai_da_aba_a_resolver()
    {
        var t = RenderComponent<Conciliacao>();
        Esperar(t, () => t.FindAll("[data-pares] li[data-par]").Count > 0 && t.FindAll("[data-acao=confirmar]").Count > 0);
        var par = t.FindAll("li[data-par]").First(l => l.QuerySelector("[data-acao=confirmar]") is not null);
        var id = par.GetAttribute("data-par")!;
        par.GetAttribute("data-chave").Should().Be(id);

        var encaixar = JSInterop.SetupVoid("cdmlAnima.listas.encaixar", _ => true);
        par.QuerySelector("[data-acao=confirmar]")!.Click();

        // Durante o encaixe, o par continua à vista, já "Conciliado"
        Esperar(t, () => t.FindAll($"li[data-par='{id}'].par--conciliado[data-confirmado]").Count == 1);
        JSInterop.VerifyInvoke("cdmlAnima.listas.encaixar").Arguments[0].Should().Be($"[data-par=\"{id}\"]");
        var segurado = t.Find($"li[data-par='{id}']");
        segurado.ClassList.Should().Contain("par--conciliado");
        segurado.TextContent.Should().Contain("Conferido");
        encaixar.SetVoidResult();

        Esperar(t, () => t.FindAll($"li[data-par='{id}']").Count == 0);
        ((string[])JSInterop.VerifyInvoke("cdmlAnima.listas.sair").Arguments[1]!).Should().Equal(id);
    }

    [Fact]
    public void Conciliacao_confirmar_as_sugeridas_confirma_linha_a_linha_e_tira_da_fila()
    {
        var t = RenderComponent<Conciliacao>();
        Esperar(t, () => t.FindAll("[data-acao=confirmar]").Count > 0);
        var sugeridas = t.FindAll("li[data-par]").Where(l => l.QuerySelector("[data-acao=confirmar]") is not null).Select(l => l.GetAttribute("data-par")!).ToList();

        var cascata = JSInterop.SetupVoid("cdmlAnima.listas.cascata", _ => true);
        Esperar(t, () => t.FindAll("[data-acao-trilha=confirmar-sugeridas]").Count == 1);   // a confirmação em lote mora na etapa da trilha
        t.Find("[data-acao-trilha=confirmar-sugeridas]").Click();
        ResponderSim(t);

        Esperar(t, () => t.FindAll("li[data-par][data-confirmado]").Count == sugeridas.Count);
        JSInterop.VerifyInvoke("cdmlAnima.listas.cascata").Arguments[1].Should().Be("[data-par][data-confirmado]");
        t.FindAll("li[data-par][data-confirmado]").Select(l => l.GetAttribute("data-par")).Should().BeEquivalentTo(sugeridas);
        cascata.SetVoidResult();

        Esperar(t, () => t.FindAll("[data-confirmado]").Count == 0 && t.FindAll("[data-acao=confirmar]").Count == 0);
        ((string[])JSInterop.VerifyInvoke("cdmlAnima.listas.sair").Arguments[1]!).Should().BeEquivalentTo(sugeridas);
    }
}
