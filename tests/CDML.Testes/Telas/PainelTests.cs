using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

public class PainelTests : ContextoDasTelas
{
    private sealed class PainelQueFalha : IPainelFinanceiro
    {
        public int Leituras { get; private set; }
        public bool Falhar { get; set; } = true;
        public Task<PainelDoFinanceiro> LerAsync(int ano, int mes, CancellationToken ct = default)
        {
            Leituras++;
            if (Falhar) throw new InvalidOperationException("banco fora");
            return Task.FromResult(Vazio);
        }
    }

    private sealed class PainelFixo(PainelDoFinanceiro p) : IPainelFinanceiro
    {
        public Task<PainelDoFinanceiro> LerAsync(int ano, int mes, CancellationToken ct = default) => Task.FromResult(p);
    }

    private const string Nbsp = "\u00a0";
    private static readonly PainelDoFinanceiro Vazio = new(true, new(0, 0, null, 0, 0, 0, null, 0, 0), null, [], new(0, 0, 0, [0, 0], [0, 0], 0, 0, 0), []);

    /// <summary>Com movimento, mas sem nada vencido, a vencer ou a fazer: o painel de um dia calmo.</summary>
    private static readonly PainelDoFinanceiro Calmo = Vazio with { SemMovimento = false };

    private static void EsperarPronto(IRenderedComponent<Painel> tela) =>
        Esperar(tela, () => tela.FindAll("[data-destaque]").Count == 1 && tela.FindAll("[data-origem]").Count > 0);

    [Fact]
    public void Pronto_mostra_o_destaque_a_faixa_a_frase_a_fila_e_a_tabela_por_origem()
    {
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);

        tela.Find("#destaque-titulo").TextContent.Should().Be("Recebido em novembro");
        tela.FindAll("section.destaque").Should().ContainSingle("o cartão em destaque é um por tela");
        tela.Find("[data-destaque] .valor--destaque .valor__moeda").TextContent.Should().Be("R$");
        tela.Find("[data-destaque] .destaque__apoio").TextContent.Should().StartWith("de R$").And.EndWith("previstos no período");
        tela.Find("[data-destaque-variacao]").TextContent.Should().EndWith("abaixo do previsto até hoje", "a variação vem da série do motor");
        tela.Find("[data-destaque-tendencia]").GetAttribute("aria-label").Should().StartWith("Recebido R$");

        tela.FindAll(".indicador .indicador__rotulo").Select(r => r.TextContent).Should().Equal("A receber vencido", "A receber hoje", "A pagar hoje", "Saldo nas contas");
        tela.FindAll(".indicador .quadrado-icone, .indicador [class*=estado-v5__icone]").Should().BeEmpty("a v6 tirou a pastilha de ícone do indicador");

        tela.Find("[data-notou]").TextContent.Should().Contain("a receber em atraso").And.Contain("O mais antigo venceu há");
        tela.FindAll("[data-notou] mark").Should().HaveCount(3);

        tela.Find("#fila-titulo").TextContent.Should().Be("Precisa de você");
        tela.Find("#origem-titulo").TextContent.Should().Be("A receber por origem");
        tela.FindAll(".rosca__fatia, svg.rosca-v5__svg").Should().BeEmpty("a receber por origem é tabela, não rosca");
    }

    [Fact]
    public void A_tela_tem_uma_acao_principal_so()
    {
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);

        tela.FindAll(".botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Registrar recebimento");
    }

    [Fact]
    public async Task A_fila_traz_numero_grande_titulo_apoio_e_o_botao_que_leva_a_tela_que_resolve_na_ordem_do_servico()
    {
        var tela = RenderComponent<Painel>();
        Esperar(tela, () => tela.FindAll("[data-fila-linha]").Count > 0);
        var esperado = (await Services.GetRequiredService<IPainelFinanceiro>().LerAsync(2026, 11)).Pendencias;

        var linhas = tela.FindAll("[data-fila-linha]");
        linhas.Should().HaveCount(esperado.Count);
        linhas.Select(l => l.QuerySelector(".fila__texto .forte")!.TextContent).Should().Equal(esperado.Select(p => p.Titulo), "a ordem (do mais urgente ao menos) é a do serviço; a tela não reordena");
        linhas.Select(l => l.QuerySelector(".fila__n")!.TextContent).Should().Equal(esperado.Select(p => p.Quantidade.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        linhas.Select(l => l.QuerySelector("a.botao")!.GetAttribute("href")).Should().Equal(esperado.Select(p => p.Href));
        linhas[0].QuerySelector(".fila__n")!.ClassList.Should().Contain("fila__n--erro");
        linhas[0].QuerySelector(".fila__texto .suave")!.TextContent.Should().Contain("venceu em").And.Contain("R$");
        linhas[0].QuerySelector("a.botao")!.GetAttribute("aria-label").Should().StartWith("Cobrar: ");
    }

    [Fact]
    public async Task A_tabela_por_origem_tem_uma_linha_por_origem_e_o_total_fecha()
    {
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);
        var origens = await Services.GetRequiredService<IPainelVivo>().PorOrigemAsync();

        var linhas = tela.FindAll("[data-origem]");
        linhas.Select(l => l.QuerySelector("a")!.TextContent).Should().Equal(origens.Select(o => o.Nome));
        linhas[0].QuerySelector("a")!.GetAttribute("href").Should().StartWith("receber");
        var total = tela.Find("[data-origem-total]");
        total.QuerySelector(".valor")!.TextContent.Should().Be("R$" + CDML.Web.Design.Formato.Dinheiro(origens.Sum(o => o.Valor)).Replace("R$\u00a0", string.Empty, StringComparison.Ordinal));
        total.QuerySelectorAll("td")[1].TextContent.Should().Be(origens.Sum(o => o.Titulos!.Value).ToString(System.Globalization.CultureInfo.InvariantCulture));
        tela.FindAll("[data-origem] .selo--erro").Should().HaveCount(origens.Count(o => o.TemVencido), "quem tem vencido diz que tem");
    }

    [Fact]
    public void O_ponto_de_interrogacao_diz_para_que_a_tela_serve_e_explica_os_termos()
    {
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);

        tela.Find("[data-ajuda-da-tela]").Click();
        Esperar(tela, () => tela.FindAll("[data-popout-ajuda]").Count == 1);   // o clique entra na fila do renderizador

        var pop = tela.Find("[data-popout-ajuda]");
        pop.TextContent.Should().Contain("Mostra o que entrou no período");
        tela.FindAll(".ajuda-tela__termos dt").Select(d => d.TextContent).Should().Equal("Previsto", "Vencido", "O sistema notou");
        pop.TextContent.Should().Contain("regra fixa", "a tela diz que a frase é regra, não sugere outra coisa");
    }

    [Fact]
    public void Um_pop_out_por_vez_registrar_fecha_a_ajuda_e_a_ajuda_fecha_o_registrar()
    {
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);

        tela.Find("[data-ajuda-da-tela]").Click();
        Esperar(tela, () => tela.FindAll("[data-popout-ajuda]").Count == 1);
        tela.Find("[data-acao=registrar-topo]").Click();
        Esperar(tela, () => tela.FindAll("[data-popout-recebimento] #r-devedor").Count == 1);
        tela.FindAll("[data-popout-ajuda]").Should().BeEmpty();
        tela.Find("#r-devedor").TextContent.Should().Contain("quem pagou?");
        tela.Find("[data-acao=confirmar-baixa]").HasAttribute("disabled").Should().BeTrue("sem devedor não se registra");

        tela.Find("[data-ajuda-da-tela]").Click();
        Esperar(tela, () => tela.FindAll("[data-popout-ajuda]").Count == 1);
        tela.FindAll("[data-popout-recebimento]").Should().BeEmpty();
    }

    [Fact]
    public void A_aba_30_dias_troca_o_destaque()
    {
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);

        tela.FindAll(".segmento").First(b => b.TextContent.Contains("30 dias", StringComparison.Ordinal)).Click();
        Esperar(tela, () => tela.Find("#destaque-titulo").TextContent == "Recebido nos próximos 30 dias");
    }

    // ---------- pop-outs dos números: detalhe no lugar, um por vez ----------

    /// <summary>O serviço da prévia com UM método trocado (para forçar espera, vazio ou falha dentro do pop-out).</summary>
    public class Trocado<T> : System.Reflection.DispatchProxy where T : class
    {
        internal T Base { get; set; } = null!;
        internal string Metodo { get; set; } = string.Empty;
        internal Func<object?[], object?> Troca { get; set; } = null!;

        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.Name == Metodo ? Troca(args!) : targetMethod.Invoke(Base, args);
    }

    private static T Trocar<T>(T base_, string metodo, Func<object?[], object?> troca) where T : class
    {
        var p = System.Reflection.DispatchProxy.Create<T, Trocado<T>>();
        var t = (Trocado<T>)(object)p;
        (t.Base, t.Metodo, t.Troca) = (base_, metodo, troca);
        return p;
    }

    private void TrocarListaDeTitulos(Func<FiltroDeTitulos, Task<ListaDeTitulos>?> troca) => Services.AddScoped<IContasAReceber>(sp =>
    {
        var real = ActivatorUtilities.CreateInstance<CDML.Web.Previa.ContasAReceberDaPrevia>(sp);
        return Trocar<IContasAReceber>(real, nameof(IContasAReceber.ListarAsync), a => troca((FiltroDeTitulos)a[0]!) ?? real.ListarAsync((FiltroDeTitulos)a[0]!));
    });

    private void TrocarListaDeContas(Func<Task<ListaDeContas>> troca) => Services.AddScoped<IContasAPagar>(sp =>
        Trocar<IContasAPagar>(ActivatorUtilities.CreateInstance<CDML.Web.Previa.ContasAPagarDaPrevia>(sp), nameof(IContasAPagar.ListarAsync), _ => troca()));

    private static IRefreshableElementCollection<AngleSharp.Dom.IElement> Popouts(IRenderedComponent<Painel> tela) => tela.FindAll("[data-popout-detalhe], [data-popout-ajuda], [data-popout-recebimento]");

    private static void Abrir(IRenderedComponent<Painel> tela, string chave)
    {
        tela.Find($"[data-indicador-abre={chave}]").Click();
        Esperar(tela, () => tela.FindAll($"[data-popout-detalhe={chave}]").Count == 1);
    }

    [Fact]
    public void Os_quatro_indicadores_sao_botoes_com_rotulo_e_abrem_pop_out_um_por_vez()
    {
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);

        var gatilhos = tela.FindAll("[data-indicador-abre]");
        gatilhos.Select(g => g.GetAttribute("data-indicador-abre")).Should().Equal("vencido", "hoje", "pagar", "saldo");
        gatilhos.Should().OnlyContain(g => g.TagName == "BUTTON" && g.GetAttribute("aria-expanded") == "false" && g.GetAttribute("aria-haspopup") == "dialog");
        gatilhos[0].TextContent.Should().StartWith("A receber vencido", "o botão diz o que é: rótulo, valor e apoio estão dentro dele");

        foreach (var (chave, rotulo) in new[] { ("vencido", "Títulos vencidos"), ("hoje", "Títulos que vencem hoje"), ("pagar", "Contas que vencem hoje"), ("saldo", "Saldo por conta") })
        {
            Abrir(tela, chave);
            Popouts(tela).Should().ContainSingle("um pop-out aberto por vez").Which.GetAttribute("aria-label").Should().Be(rotulo);
            tela.Find($"[data-popout-detalhe={chave}]").GetAttribute("role").Should().Be("dialog");
            tela.FindAll("[data-indicador-abre][aria-expanded=true]").Should().ContainSingle().Which.GetAttribute("data-indicador-abre").Should().Be(chave);
        }
    }

    [Fact]
    public void Vencido_mostra_os_titulos_vencidos_com_o_total_do_indicador_e_a_porta_para_contas_a_receber()
    {
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);
        Abrir(tela, "vencido");
        Esperar(tela, () => tela.FindAll("[data-popout-detalhe=vencido] .lista-curta__linha").Count > 0);

        var pop = tela.Find("[data-popout-detalhe=vencido]");
        pop.QuerySelectorAll(".lista-curta__linha").Should().HaveCount(2, "os dois títulos vencidos da prévia");
        pop.QuerySelector(".popout__total")!.TextContent.Replace(Nbsp, string.Empty, StringComparison.Ordinal)
            .Should().Be(tela.Find("[data-indicador=vencido]").TextContent, "o total do pop-out é o do indicador");
        pop.QuerySelector(".lista-curta__valor")!.TextContent.Should().Contain("R$");
        var porta = pop.QuerySelector("a.popout__link")!;
        porta.GetAttribute("href").Should().Be("receber?situacao=vencido", "a porta abre a lista já filtrada pelos vencidos");
        porta.TextContent.Should().Be("Abrir os 2 títulos vencidos", "o número da porta é o dos títulos que o pop-out leu, com o mesmo filtro");
    }

    [Fact]
    public async Task A_receber_hoje_pede_so_os_titulos_de_hoje_e_a_pagar_hoje_lista_as_contas_com_a_porta()
    {
        FiltroDeTitulos? pedido = null;
        TrocarListaDeTitulos(f => { if (f.Situacao == SituacaoDoTitulo.VenceHoje) pedido = f; return null; });
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);

        Abrir(tela, "hoje");
        Esperar(tela, () => tela.FindAll("[data-popout-detalhe=hoje] .lista-curta__linha").Count > 0);
        var indicadores = (await Services.GetRequiredService<IPainelFinanceiro>().LerAsync(2026, 11)).Indicadores;
        tela.FindAll("[data-popout-detalhe=hoje] .lista-curta__linha").Should().HaveCount(indicadores.TitulosHoje, "a lista do pop-out fecha com a contagem do indicador");
        pedido.Should().NotBeNull();
        (pedido!.De, pedido.Ate).Should().Be((new DateOnly(2026, 11, 12), new DateOnly(2026, 11, 12)), "a data vai no pedido: sobre o motor, a situação sozinha traria tudo o que está em aberto");

        Abrir(tela, "pagar");
        Esperar(tela, () => tela.FindAll("[data-popout-detalhe=pagar] .lista-curta__linha").Count > 0);
        var pop = tela.Find("[data-popout-detalhe=pagar]");
        pop.QuerySelectorAll(".lista-curta__linha").Should().HaveCount(indicadores.ContasHoje, "idem para as contas a pagar");
        pop.QuerySelector("a.popout__link")!.GetAttribute("href").Should().Be("pagar?situacao=hoje", "a porta abre a lista já filtrada pelas contas de hoje");
        pop.QuerySelector("a.popout__link")!.TextContent.Should().Be($"Abrir as {indicadores.ContasHoje} contas que vencem hoje");
        pop.QuerySelector(".popout__total")!.TextContent.Should().StartWith("R$");
    }

    [Fact]
    public void Saldo_mostra_cada_conta_com_ate_quando_o_extrato_foi_conferido_e_a_porta_para_a_conciliacao()
    {
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);
        Esperar(tela, () => tela.Find("[data-indicador=saldo]").TextContent.Length > 0);
        Abrir(tela, "saldo");
        Esperar(tela, () => tela.FindAll("[data-popout-detalhe=saldo] dt").Count > 0);

        var pop = tela.Find("[data-popout-detalhe=saldo]");
        pop.TextContent.Should().Contain("Banco Pioneiro").And.Contain("extrato conferido até");
        pop.QuerySelectorAll("dt").Length.Should().Be(pop.QuerySelectorAll("dd").Length);
        pop.QuerySelector("a.popout__link")!.GetAttribute("href").Should().Be("conciliacao");
    }

    [Fact]
    public void O_pop_out_fecha_com_Esc_com_o_fechar_com_clique_fora_e_com_o_proprio_indicador()
    {
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);

        Abrir(tela, "vencido");
        tela.Find("[data-indicador-abre=vencido]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        Esperar(tela, () => Popouts(tela).Count == 0);
        JSInterop.VerifyFocusAsyncInvoke();   // o foco volta ao indicador

        Abrir(tela, "vencido");
        tela.Find("[data-popout-detalhe=vencido]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        Esperar(tela, () => Popouts(tela).Count == 0);

        Abrir(tela, "saldo");
        tela.Find("[data-clique-fora]").Click();
        Esperar(tela, () => Popouts(tela).Count == 0);
        tela.FindAll("[data-clique-fora]").Should().BeEmpty();

        Abrir(tela, "pagar");
        tela.Find("[data-popout-detalhe=pagar] .popout__fechar").Click();
        Esperar(tela, () => Popouts(tela).Count == 0);

        Abrir(tela, "hoje");
        tela.Find("[data-indicador-abre=hoje]").Click();
        Esperar(tela, () => Popouts(tela).Count == 0);
    }

    [Fact]
    public void Abrir_a_ajuda_ou_o_recebimento_fecha_o_pop_out_do_numero()
    {
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);

        Abrir(tela, "vencido");
        tela.Find("[data-ajuda-da-tela]").Click();
        Esperar(tela, () => tela.FindAll("[data-popout-ajuda]").Count == 1);
        Popouts(tela).Should().ContainSingle();

        Abrir(tela, "saldo");
        Popouts(tela).Should().ContainSingle("o número fecha a ajuda");
        tela.Find("[data-acao=registrar-topo]").Click();
        Esperar(tela, () => tela.FindAll("[data-popout-recebimento]").Count == 1);
        Popouts(tela).Should().ContainSingle();
    }

    [Fact]
    public void Dentro_do_pop_out_carregando_vazio_e_falha_tem_caras_diferentes()
    {
        var espera = new TaskCompletionSource<ListaDeTitulos>();
        var modo = "espera";
        TrocarListaDeTitulos(f => f.Situacao != SituacaoDoTitulo.Vencido ? null : modo switch
        {
            "espera" => espera.Task,
            "falha" => Task.FromException<ListaDeTitulos>(new InvalidOperationException("banco fora")),
            _ => Task.FromResult(new ListaDeTitulos([], new ContagemDeTitulos(0, 0, 0, 0, 0), 0m, 0))
        });
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);

        Abrir(tela, "vencido");
        var pop = tela.Find("[data-popout-detalhe=vencido]");
        pop.QuerySelectorAll(".esqueleto").Should().NotBeEmpty("carregando: esqueleto");
        pop.TextContent.Should().NotContain("Nenhum título").And.NotContain("Não consegui");
        pop.QuerySelector("a.popout__link").Should().NotBeNull("a porta existe mesmo antes da lista");
        espera.SetResult(new ListaDeTitulos([], new ContagemDeTitulos(0, 0, 0, 0, 0), 0m, 0));
        Esperar(tela, () => tela.Find("[data-popout-detalhe=vencido]").TextContent.Contains("Nenhum título.", StringComparison.Ordinal));
        tela.FindAll("[data-popout-detalhe=vencido] .esqueleto, [data-popout-falha]").Should().BeEmpty("vazio: frase, sem esqueleto e sem alerta");

        modo = "falha";
        tela.Find("[data-indicador-abre=vencido]").Click();
        Esperar(tela, () => Popouts(tela).Count == 0);
        Abrir(tela, "vencido");
        Esperar(tela, () => tela.FindAll("[data-popout-falha]").Count == 1);
        tela.Find("[data-popout-falha]").GetAttribute("role").Should().Be("alert");
        tela.Find("[data-popout-falha]").TextContent.Should().Contain("Não consegui ler os títulos");
        tela.Find("[data-popout-detalhe=vencido]").TextContent.Should().NotContain("Nenhum título", "não consegui ler nunca se parece com não há nada");

        // a falha de um pop-out não contamina o próximo
        Abrir(tela, "saldo");
        tela.FindAll("[data-popout-falha]").Should().BeEmpty();
    }

    [Fact]
    public void A_pagar_hoje_sem_contas_diz_que_nao_ha_e_com_falha_diz_que_nao_leu()
    {
        var falhar = false;
        TrocarListaDeContas(() => falhar ? Task.FromException<ListaDeContas>(new InvalidOperationException("banco fora"))
            : Task.FromResult(new ListaDeContas([], new ContagemDeContas(0, 0, 0, 0, 0), new IndicadoresDeContas(0, 0, 0, 0, null, 0, 0, 0), 0m)));
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);

        Abrir(tela, "pagar");
        Esperar(tela, () => tela.FindAll("[data-popout-detalhe=pagar] [data-popout-vazio]").Count == 1);
        tela.Find("[data-popout-vazio]").TextContent.Should().Be("Nenhuma conta vence hoje.");

        falhar = true;
        tela.Find("[data-indicador-abre=pagar]").Click();
        Esperar(tela, () => Popouts(tela).Count == 0);
        Abrir(tela, "pagar");
        Esperar(tela, () => tela.FindAll("[data-popout-falha]").Count == 1);
        tela.Find("[data-popout-falha]").TextContent.Should().Contain("Não consegui ler as contas");
        tela.FindAll("[data-popout-vazio]").Should().BeEmpty();
    }

    [Fact]
    public void Saldo_que_nao_foi_lido_diz_que_nao_leu_dentro_do_pop_out()
    {
        Services.AddSingleton<IPainelVivo>(new PainelVivoQueFalha());
        var tela = RenderComponent<Painel>();
        Esperar(tela, () => tela.FindAll("[data-falha-do-periodo]").Count == 1);

        Abrir(tela, "saldo");
        tela.Find("[data-popout-detalhe=saldo] [data-popout-falha]").TextContent.Should().Contain("Não consegui ler o saldo por conta");
        tela.FindAll("[data-popout-detalhe=saldo] dt, [data-popout-detalhe=saldo] .esqueleto").Should().BeEmpty();
    }

    [Fact]
    public void Na_tabela_o_nome_e_o_link_e_o_valor_abre_os_titulos_daquela_origem()
    {
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);

        var linha = tela.FindAll("[data-origem]")[0];
        var nome = linha.QuerySelector("td a")!.TextContent;
        linha.QuerySelector("td a")!.GetAttribute("href").Should().StartWith("receber", "o nome continua sendo a porta");
        var gatilho = tela.Find("[data-origem-abre='0']");
        gatilho.GetAttribute("aria-label").Should().EndWith($"a receber de {nome}: ver os títulos");
        gatilho.GetAttribute("aria-expanded").Should().Be("false");

        gatilho.Click();
        Esperar(tela, () => tela.FindAll("[data-popout-detalhe=origem-0] .lista-curta__linha").Count > 0);
        var pop = tela.Find("[data-popout-detalhe=origem-0]");
        pop.GetAttribute("aria-label").Should().Be($"Títulos de {nome}");
        pop.QuerySelectorAll(".lista-curta__linha .forte").Should().OnlyContain(d => d.TextContent == nome, "só os títulos daquela origem");
        pop.QuerySelector("a.popout__link")!.GetAttribute("href").Should().Be(linha.QuerySelector("td a")!.GetAttribute("href"));
        Popouts(tela).Should().ContainSingle();

        tela.Find("[data-origem-abre='1']").Click();
        Esperar(tela, () => tela.FindAll("[data-popout-detalhe=origem-1]").Count == 1);
        Popouts(tela).Should().ContainSingle("um por vez também na tabela");
        tela.Find("[data-popout-detalhe=origem-1]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        Esperar(tela, () => Popouts(tela).Count == 0);
    }

    [Fact]
    public void A_linha_de_tendencia_le_o_valor_de_cada_dia_no_cursor_e_no_teclado()
    {
        var tela = RenderComponent<Painel>();
        EsperarPronto(tela);

        tela.Find("[data-destaque-leitura]").TextContent.Should().BeEmpty("sem cursor nem foco, nenhuma leitura");
        tela.FindAll(".destaque__alvo").Should().HaveCount(30, "um alvo por dia de novembro");
        tela.FindAll(".destaque__alvo")[3].TriggerEvent("onmouseenter", new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        Esperar(tela, () => tela.Find("[data-destaque-leitura]").TextContent.StartsWith("04/11 · R$", StringComparison.Ordinal));
        tela.Find("[data-destaque-leitura]").TextContent.Should().Contain(" de R$", "até hoje: recebido de previsto");

        tela.Find("[data-destaque-tendencia]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "End" });
        Esperar(tela, () => tela.Find("[data-destaque-leitura]").TextContent.StartsWith("30/11 · previsto R$", StringComparison.Ordinal));
        tela.Find("[data-destaque-tendencia]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        Esperar(tela, () => tela.Find("[data-destaque-leitura]").TextContent.Length == 0);
    }

    private sealed class PainelVivoSemAsLeiturasNovas(IPainelVivo base_) : IPainelVivo
    {
        public Task<PeriodoDoPainel> PeriodoAsync(AbaDoPainel aba, CancellationToken ct = default) => base_.PeriodoAsync(aba, ct);
        public async Task<SaldosDasContas> SaldosAsync(CancellationToken ct = default) => (await base_.SaldosAsync(ct)) with { Variacao = null };
        public async Task<IReadOnlyList<FatiaDaOrigem>> PorOrigemAsync(CancellationToken ct = default) => (await base_.PorOrigemAsync(ct)).Select(f => f with { Titulos = null }).ToList();
    }

    private sealed class PainelVivoComVariacao(IPainelVivo base_) : IPainelVivo
    {
        public Task<PeriodoDoPainel> PeriodoAsync(AbaDoPainel aba, CancellationToken ct = default) => base_.PeriodoAsync(aba, ct);
        public async Task<SaldosDasContas> SaldosAsync(CancellationToken ct = default) => (await base_.SaldosAsync(ct)) with { Variacao = 1234.56m };
        public Task<IReadOnlyList<FatiaDaOrigem>> PorOrigemAsync(CancellationToken ct = default) => base_.PorOrigemAsync(ct);
    }

    [Fact]
    public void Sem_a_variacao_do_saldo_e_sem_a_contagem_de_titulos_nada_e_inventado_e_com_elas_aparecem()
    {
        Services.AddScoped<IPainelVivo>(sp => new PainelVivoSemAsLeiturasNovas(new CDML.Web.Previa.PainelVivoDaPrevia(sp.GetRequiredService<CDML.Web.Previa.BancoDaPrevia>())));
        var sem = RenderComponent<Painel>();
        EsperarPronto(sem);
        sem.FindAll("[data-saldo-variacao]").Should().BeEmpty("sem a leitura, nenhum número no lugar");
        sem.FindAll("[data-por-origem] thead th").Select(t => t.TextContent).Should().Equal("Origem", "A receber", "Situação");

        using var ctx = new ContextoDasTelas();
        ctx.Services.AddScoped<IPainelVivo>(sp => new PainelVivoComVariacao(new CDML.Web.Previa.PainelVivoDaPrevia(sp.GetRequiredService<CDML.Web.Previa.BancoDaPrevia>())));
        var com = ctx.RenderComponent<Painel>();
        Esperar(com, () => com.FindAll("[data-saldo-variacao]").Count == 1);
        com.Find("[data-saldo-variacao]").TextContent.Should().Contain("+ R$\u00a01.234,56 no mês");
        com.FindAll("[data-por-origem] thead th").Select(t => t.TextContent).Should().Equal("Origem", "Títulos", "A receber", "Situação");
    }

    [Fact]
    public void Dia_calmo_sem_frase_o_bloco_nao_aparece_e_a_fila_diz_que_nada_pede_acao()
    {
        Services.AddSingleton<IPainelFinanceiro>(new PainelFixo(Calmo));
        var tela = RenderComponent<Painel>();
        Esperar(tela, () => tela.FindAll("[data-fila]").Count == 1);

        tela.FindAll("[data-notou]").Should().BeEmpty("sem dado suficiente não há frase: nunca um palpite");
        tela.Find("[data-fila-vazia]").TextContent.Should().Be("Nada pede ação hoje.");
        tela.FindAll("[data-fila-linha]").Should().BeEmpty();
    }

    private sealed class PainelVivoQueFalha : IPainelVivo
    {
        public Task<PeriodoDoPainel> PeriodoAsync(AbaDoPainel aba, CancellationToken ct = default) => throw new InvalidOperationException("banco fora");
        public Task<SaldosDasContas> SaldosAsync(CancellationToken ct = default) => throw new InvalidOperationException("banco fora");
        public Task<IReadOnlyList<FatiaDaOrigem>> PorOrigemAsync(CancellationToken ct = default) => throw new InvalidOperationException("banco fora");
    }

    [Fact]
    public void Se_o_periodo_e_a_origem_nao_sao_lidos_a_tela_diz_que_nao_leu_e_nao_mostra_zero_nem_vazio()
    {
        Services.AddSingleton<IPainelVivo>(new PainelVivoQueFalha());
        var tela = RenderComponent<Painel>();
        Esperar(tela, () => tela.FindAll("[data-falha-do-periodo]").Count == 1);

        tela.Find("[data-falha-do-periodo]").TextContent.Should().Contain("Não consegui ler o recebido do período");
        tela.FindAll("[data-destaque]").Should().BeEmpty("não leu não é zero");
        tela.Find("[data-por-origem] [role=alert]").TextContent.Should().Contain("Não consegui ler o que há a receber por origem");
        tela.FindAll("[data-origem-vazia]").Should().BeEmpty("não consegui ler nunca se parece com não há nada");
        tela.FindAll("[data-fila-linha]").Should().NotBeEmpty("o que foi lido continua na tela");
    }

    [Fact]
    public void Falha_tem_cara_de_falha_e_tentar_de_novo_le_outra_vez()
    {
        var falso = new PainelQueFalha();
        Services.AddSingleton<IPainelFinanceiro>(falso);
        var tela = RenderComponent<Painel>();
        Esperar(tela, () => tela.FindAll("[data-estado=falha]").Count == 1);
        tela.Find("[data-estado=falha]").TextContent.Should().Contain("Falha ao carregar o painel").And.Contain("12/11/2026 às 10:00");

        falso.Falhar = false;
        tela.Find("[data-estado=falha] button").Click();
        Esperar(tela, () => tela.FindAll("[data-estado=vazio]").Count == 1);
        falso.Leituras.Should().Be(2);
        tela.Find(".passo-cartao__lista").TextContent.Should().Contain("Cadastrar as contas do banco e do caixa");
    }

    [Fact]
    public void Enquanto_le_mostra_esqueleto_e_avisa_o_leitor_de_tela()
    {
        var espera = new TaskCompletionSource<PainelDoFinanceiro>();
        Services.AddSingleton<IPainelFinanceiro>(new PainelQueEspera(espera.Task));
        var tela = RenderComponent<Painel>();

        tela.Find("[role=status]").TextContent.Should().Be("Carregando o painel…");
        tela.Find("[data-estado=carregando]").QuerySelectorAll(".esqueleto").Should().NotBeEmpty();
        tela.FindAll("[data-estado=falha], [data-estado=vazio]").Should().BeEmpty();
        espera.SetResult(Vazio);
    }

    private sealed class PainelQueEspera(Task<PainelDoFinanceiro> t) : IPainelFinanceiro
    {
        public Task<PainelDoFinanceiro> LerAsync(int ano, int mes, CancellationToken ct = default) => t;
    }
}
