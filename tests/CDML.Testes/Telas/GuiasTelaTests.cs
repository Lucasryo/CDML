using Bunit;
using CDML.Aplicacao.Faturamento;
using CDML.Dominio.Faturamento;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Ligacoes;
using CDML.Web.Moldura;
using CDML.Web.Telas.Faturamento;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// A tela Guias sobre a prévia (Guia e ConvenioDeFaturamento do domínio, Conferencia.Pendencias da aplicação; dados de dados-f1.md).
/// Hoje: 12/11/2026. Prontas: 153 (A), 154 (C), 155 e 156 (B), 157 (A). Rascunhos com pendência: 158 (carteirinha vencida),
/// 159 (acupuntura sem senha), 160 (T4 sem preço). Baixadas: 146 (portal 4820131902, A), 147, 149, 150, 152. Pagas: 141, 142.
/// </summary>
public class GuiasTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Guias> Abrir()
    {
        var t = RenderComponent<Guias>();
        Esperar(t, () => t.FindAll("li[data-guia]").Count > 0 && t.FindAll("[data-total]").Count > 0 && t.FindAll("[data-com-pendencia]").Count == 1);
        return t;
    }

    /// <summary>A linha da guia, em qualquer página da lista (10 por página): a lista fica na página dela.</summary>
    private static AngleSharp.Dom.IElement LinhaDa(IRenderedFragment t, long numero) =>
        NaLista(t, "li[data-guia]", l => l.GetAttribute("data-guia-numero") == numero.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>
    /// Marca a guia: leva a linha à página da lista (pode trocar de página e esperar) e, já na página, acha de novo e clica
    /// dentro da fila do renderizador, porque o redesenho da marcação troca os manipuladores (corrida vista na CI).
    /// </summary>
    private static void Marcar(IRenderedFragment t, long numero, bool comShift = false)
    {
        LinhaDa(t, numero);
        var n = numero.ToString(System.Globalization.CultureInfo.InvariantCulture);
        NaFila(t, () => t.Find($"li[data-guia][data-guia-numero='{n}'] [data-marcar]").Click(new MouseEventArgs { ShiftKey = comShift }));
    }

    /// <summary>Leva a linha à página e clica no elemento dela dentro da fila do renderizador.</summary>
    private static void NaLinha(IRenderedFragment t, long numero, string seletor)
    {
        LinhaDa(t, numero);
        var n = numero.ToString(System.Globalization.CultureInfo.InvariantCulture);
        NaFila(t, () => t.Find($"li[data-guia][data-guia-numero='{n}'] {seletor}").Click());
    }

    private string UltimaNotificacao() => Services.GetRequiredService<Notificacoes>().Itens[^1].Texto;

    [Fact]
    public void Abre_com_os_chips_reais_os_totais_o_prazo_em_cor_e_a_acao_de_cada_linha()
    {
        var t = Abrir();

        // Os quatro números do ciclo no topo (contagem em destaque, valor no apoio) e as abas de situação com a contagem
        var numeros = t.FindAll("[data-total]");
        numeros.Select(c => c.QuerySelector(".indicador__rotulo")!.TextContent).Should().Equal("Rascunho", "Pronta para baixar", "Baixada · aguardando pagamento", "Paga");
        numeros.Select(c => c.QuerySelector("[data-total-conta]")!.TextContent).Should().Equal("6", "5", "5", "3");
        t.Find("[data-total=pronta] [data-total-valor]").TextContent.Should().Contain("443,94", "a soma das 5 prontas de dados-f1.md");
        t.FindAll(".segmentado--abas [role=tab]").Select(a => a.TextContent.Replace("\u00a0", "", StringComparison.Ordinal)).Should().Equal("Rascunhos6", "Prontas para baixar5", "Baixadas5", "Pagas3", "Em recurso5", "Perdas1", "Todas25");
        t.Find("#aba-todas").GetAttribute("aria-selected").Should().Be("true");
        t.FindAll(".chip-resumo, .linha-guia__detalhe").Should().BeEmpty("a lista é tabela com fio e o detalhe fica no painel ao lado");
        t.Find("[data-com-pendencia]").TextContent.Should().Be("3 com pendência");

        t.FindAll("li[data-guia]").Should().HaveCount(10, "10 por página (docs/design-system/listas.md)");
        t.Find("[data-pagina-contagem]").TextContent.Should().Be("1–10 de 25", "as 18 do ciclo e as 7 glosadas da prévia (5 em recurso, 1 paga pelo recurso e 1 perda)");
        LinhaDa(t, 153).GetAttribute("data-acao").Should().Be("Baixar");
        LinhaDa(t, 158).GetAttribute("data-acao").Should().Be("Resolver");
        LinhaDa(t, 158).QuerySelector("[data-pendencia]")!.TextContent.Should().StartWith("A carteirinha venceu em");
        NaLinha(t, 161, ".titulo__nome");
        Esperar(t, () => t.FindAll("[data-detalhe] [data-acao-trilha=pronta]").Count == 1);   // rascunho sem pendência pede o clique explícito, na trilha do detalhe
        t.FindAll(".botao--principal").Should().HaveCount(2, "a principal da tela (Nova guia) e a da etapa que pede a pessoa");
        LinhaDa(t, 146).QuerySelector(".chip[data-situacao=baixada]")!.TextContent.Should().Be("Baixada");
        LinhaDa(t, 146).QuerySelector("[data-vence]")!.TextContent.Should().StartWith("a receber · vence");
        LinhaDa(t, 141).QuerySelector(".chip[data-situacao=paga]").Should().NotBeNull();
        LinhaDa(t, 155).QuerySelector("[data-chip-prazo]")!.GetAttribute("data-prazo").Should().Be("longe");
        LinhaDa(t, 155).QuerySelector("[data-chip-prazo]")!.TextContent.Should().Be("há 4 dias sem baixa");

        // Filtro por situação (o chip) e vista por convênio
        NaFila(t, () => t.Find("#aba-pronta").Click());
        Esperar(t, () => t.FindAll("li[data-guia]").Count == 5);
        NaFila(t, () => t.Find("#aba-convenio").Click());
        Esperar(t, () => t.FindAll("[data-grupo]").Count == 3);
        t.FindAll("[data-grupo]").Select(g => g.GetAttribute("data-grupo")).Should().Equal("Convênio Fictício A", "Convênio Fictício B", "Convênio Fictício C");
    }

    [Fact]
    public void Fechar_o_detalhe_no_x_ou_no_Esc_devolve_o_foco_ao_nome_da_guia_que_estava_aberta()
    {
        var t = Abrir();
        // O bUnit não tem navegador: a prova é a referência que cada pedido de foco leva (Blazor.focus, o caminho do
        // ElementReference.FocusAsync). A mesma guia leva sempre a mesma referência; guias diferentes, referências diferentes.
        const string focar = "Blazor._internal.domWrapper.focus";
        int Focos() => JSInterop.Invocations.Count(i => i.Identifier == focar);
        string UltimoFoco() => ((Microsoft.AspNetCore.Components.ElementReference)JSInterop.Invocations.Last(i => i.Identifier == focar).Arguments[0]!).Id;
        void Abre(long numero)
        {
            NaLinha(t, numero, ".titulo__nome");
            Esperar(t, () => t.FindAll(".guias__detalhe [data-detalhe]").Count == 1);
        }
        string FechaCom(Action fechar)
        {
            var antes = Focos();
            fechar();
            Esperar(t, () => t.FindAll(".guias__detalhe").Count == 0 && Focos() == antes + 1);
            return UltimoFoco();
        }

        // Guia paga (sem campo de baixa): o × do pop-out grande.
        Abre(141);
        var da141 = FechaCom(() => NaFila(t, () => t.Find(".guias__detalhe .flutua__fechar button").Click()));

        // Esc em qualquer ponto do painel.
        Abre(146);
        var da146 = FechaCom(() => NaFila(t, () => t.Find("[data-flutuante=detalhe-da-guia]").ParentElement!.KeyDown(new KeyboardEventArgs { Key = "Escape" })));
        da146.Should().NotBe(da141, "o foco volta para a guia que estava aberta, não para uma linha fixa");

        Abre(141);
        FechaCom(() => NaFila(t, () => t.Find("[data-flutuante=detalhe-da-guia]").ParentElement!.KeyDown(new KeyboardEventArgs { Key = "Escape" }))).Should().Be(da141, "a guia 141 de novo: a mesma referência da primeira vez");

        // Esc dentro do campo do número (guia pronta): fecha e devolve o foco do mesmo jeito, uma vez só.
        Abre(153);
        Esperar(t, () => t.FindAll("[data-campo-baixa] input").Count == 1);
        FechaCom(() => NaFila(t, () => t.Find("[data-campo-baixa] input").KeyDown(new KeyboardEventArgs { Key = "Escape" }))).Should().NotBe(da141).And.NotBe(da146);

        // Sem guia escolhida não há pop-out (telas grandes, B31): nada puxa o foco.
        t.FindAll(".guias__detalhe").Should().BeEmpty();
    }

    [Fact]
    public void Baixar_sem_o_numero_diz_o_que_fazer_junto_do_campo_e_nao_baixa()
    {
        // Achado do robô do roteiro: o clique com o campo vazio não mostrava nada (o estado "vazio" escondia a frase).
        var t = Abrir();
        NaLinha(t, 153, ".titulo__nome");
        Esperar(t, () => t.FindAll("[data-campo-baixa] input").Count == 1);
        t.Find("[data-campo-baixa]").GetAttribute("data-estado").Should().Be("normal", "vazio, antes de tentar, não acusa nada");

        NaFila(t, () => t.Find("[data-acao=confirmar-baixa]").Click());

        Esperar(t, () => t.Find("[data-campo-baixa]").GetAttribute("data-estado") == "erro");
        t.Find("[data-campo-baixa] .campo-baixa__sinal").TextContent.Should().Be("Cole o número que o portal do convênio gerou para esta guia.");
        LinhaDa(t, 153).GetAttribute("data-situacao-guia").Should().NotBe("baixada");

        NaFila(t, () => t.Find("[data-campo-baixa] input").Input("4"));
        Esperar(t, () => t.Find("[data-campo-baixa]").GetAttribute("data-estado") != "erro" || !t.Find("[data-campo-baixa] .campo-baixa__sinal").TextContent.StartsWith("Cole o número", StringComparison.Ordinal));
    }

    [Fact]
    public void Baixar_uma_cola_o_numero_Enter_marca_e_avisa_o_recebivel_sem_desfazer()
    {
        var t = Abrir();
        NaLinha(t, 153, ".titulo__nome");   // a guia pronta abre o detalhe já com o campo do número
        Esperar(t, () => t.FindAll("[data-campo-baixa] input").Count == 1);
        NaFila(t, () => t.Find("[data-campo-baixa] input").Input(""));
        Esperar(t, () => t.Find("[data-campo-baixa]").GetAttribute("data-estado") == "normal");
        NaFila(t, () => t.Find("[data-campo-baixa] input").Input("4820131902"));
        Esperar(t, () => t.Find("[data-campo-baixa] .campo-baixa__sinal").TextContent.Contains("já está na guia 146 do mesmo convênio", StringComparison.Ordinal));
        t.Find("[data-campo-baixa]").GetAttribute("data-estado").Should().Be("erro");
        NaFila(t, () => t.Find("[data-campo-baixa] input").Input("123456789012345678901"));
        Esperar(t, () => t.Find("[data-campo-baixa] .campo-baixa__sinal").TextContent == "O número do portal passa de 20 caracteres (limite do TISS): confira.");

        NaFila(t, () => t.Find("[data-campo-baixa] input").Input("4820140021"));
        Esperar(t, () => t.Find("[data-campo-baixa]").GetAttribute("data-estado") == "colado");
        NaFila(t, () => t.Find("[data-campo-baixa] input").KeyDown(new KeyboardEventArgs { Key = "Enter" }));
        ResponderSim(t);

        Esperar(t, () => Services.GetRequiredService<Notificacoes>().Itens.Count == 1);
        var aviso = Services.GetRequiredService<Notificacoes>().Itens[0];
        aviso.Texto.Should().Be($"Guia 153 baixada · + {Formato.Dinheiro(54.92m)} no recebível de Convênio Fictício A · competência 11/2026");
        aviso.Desfazer.Should().BeNull("o sistema não desfaz baixa: a correção é pelo número do portal, com motivo");
        Esperar(t, () => LinhaDa(t, 153).GetAttribute("data-situacao-guia") == "baixada");
        JSInterop.VerifyInvoke("cdmlFaturamento.marcarCampo");
        Esperar(t, () => JSInterop.Invocations.Any(i => i.Identifier == "cdmlFaturamento.focarProxima"));
    }

    [Fact]
    public async Task Lote_com_numero_repetido_e_recusado_na_tela_e_no_servico_e_nada_e_baixado()
    {
        var t = Abrir();
        // Shift-clique marca o intervalo entre a última marcada e a clicada (na ordem da lista): 155 a 157
        Marcar(t, 155);
        Esperar(t, () => t.FindAll("li[data-guia][data-marcada=true]").Count == 1);
        Marcar(t, 157, comShift: true);
        Esperar(t, () => t.FindAll("li[data-guia][data-marcada=true]").Count == 3);
        // item de lista não aceita aria-selected (WCAG 4.1.2): quem diz "marcada" ao leitor de tela é a caixa de marcar
        t.FindAll("li[data-guia][aria-selected]").Should().BeEmpty();
        t.FindAll("li[data-guia][data-marcada=true] [data-marcar]").Should().OnlyContain(c => c.HasAttribute("checked"));
        t.Find("[data-barra-lote]").TextContent.Should().Contain("3 guias").And.Contain(Formato.Dinheiro(47.27m + 176.70m + 71.80m));

        NaFila(t, () => t.Find("[data-acao=abrir-lote]").Click());
        Esperar(t, () => t.FindAll("[data-lote-campo]").Count == 3);
        var campos = t.FindAll("[data-lote-campo]");
        NaFila(t, () => t.FindAll("[data-lote-campo]")[0].Input("FB2611090045"));
        Esperar(t, () => t.Find("[data-lote-linha]").GetAttribute("data-estado") == "colado");
        NaFila(t, () => t.FindAll("[data-lote-campo]")[1].Input("FB2611090045"));
        Esperar(t, () => t.FindAll("[data-lote-linha]")[1].TextContent.Contains("Repetido na linha 1", StringComparison.Ordinal));
        NaFila(t, () => t.FindAll("[data-lote-campo]")[2].Input("4820131902"));
        Esperar(t, () => t.FindAll("[data-lote-linha]")[2].TextContent.Contains("já está na guia 146 do mesmo convênio", StringComparison.Ordinal));

        t.Find("[data-resumo-lote]").TextContent.Should().Be("3 de 3 preenchidos · 1 repetido · 1 já em outra guia");
        var botao = t.Find("[data-acao=baixar-lote]");
        botao.TextContent.Trim().Should().Be("Corrija 2 números");
        botao.GetAttribute("aria-disabled").Should().Be("true");
        NaFila(t, () => t.Find("[data-acao=baixar-lote]").Click());
        Services.GetRequiredService<Notificacoes>().Itens.Should().BeEmpty("com número a corrigir, nada vai ao serviço");

        // O serviço recusa o lote inteiro com o número repetido (tudo ou nada)
        var servico = Services.GetRequiredService<IGuiasNaTela>();
        var ids = t.FindAll("li[data-guia][data-marcada=true]").Select(l => Guid.Parse(l.GetAttribute("data-guia")!)).ToList();
        var r = (await servico.BaixarAsync(new DateOnly(2026, 11, 12), [new(ids[0], "FB2611090045"), new(ids[1], "FB2611090045")]));
        r.Ok.Should().BeFalse();
        r.Mensagem.Should().StartWith("Falha ao baixar. Nenhuma guia foi baixada.");
        (await servico.TotaisAsync(new FiltroDeGuias())).Single(x => x.Situacao == SituacaoDaGuia.Pronta).Quantidade.Should().Be(5);

        // Corrigido, "Baixar 3" grava o lote inteiro
        NaFila(t, () => t.FindAll("[data-lote-campo]")[1].Input("FB2611100046"));
        NaFila(t, () => t.FindAll("[data-lote-campo]")[2].Input("4820140022"));
        Esperar(t, () => t.Find("[data-acao=baixar-lote]").TextContent.Trim() == "Baixar 3");
        NaFila(t, () => t.Find("[data-acao=baixar-lote]").Click());
        ResponderSim(t);
        Esperar(t, () => Services.GetRequiredService<Notificacoes>().Itens.Count == 1);
        UltimaNotificacao().Should().StartWith($"3 guias baixadas · + {Formato.Dinheiro(295.77m)} nos recebíveis de 2 convênios");
        // L4: depois da resposta, o ✓ entra linha a linha no lote. Em "Todas", as baixadas continuam na lista: nada sai (L1).
        JSInterop.VerifyInvoke("cdmlAnima.listas.cascata").Arguments[1].Should().Be("[data-lote-linha]");
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "cdmlAnima.listas.sair");
        // D2 e D3: os números do topo giram com a baixa, e o que ela somou (do serviço) aparece ao lado das baixadas
        Esperar(t, () => JSInterop.Invocations.Any(i => i.Identifier == "cdmlAnima.numeros.mudar" && Equals(i.Arguments[2], $"+ {Formato.Dinheiro(295.77m)}")));
        t.Find("[data-total=baixada] [data-total-conta]").TextContent.Should().Be("8", "as 5 que já estavam e as 3 do lote");
    }

    [Fact]
    public async Task Colar_a_mais_nao_distribui_e_oferece_desfazer()
    {
        var t = Abrir();
        Marcar(t, 153);
        Esperar(t, () => t.FindAll("li[data-guia][data-marcada=true]").Count == 1);
        Marcar(t, 154);
        Esperar(t, () => t.FindAll("[data-acao=abrir-lote]").Count == 1 && t.FindAll("li[data-guia][data-marcada=true]").Count == 2);
        NaFila(t, () => t.Find("[data-acao=abrir-lote]").Click());
        Esperar(t, () => t.FindAll("[data-lote-campo]").Count == 2);
        await t.InvokeAsync(() => t.Instance.AoColarSobra(3));
        t.Find("[data-sobra]").TextContent.Should().Contain("3 números para 2 guias").And.Contain("Desfazer colagem");
        await t.InvokeAsync(() => t.Instance.AoColar(0, ["4820140031", "73019611-2"]));
        Esperar(t, () => t.FindAll("[data-lote-linha][data-estado=colado]").Count == 2);
        t.FindAll("[data-sobra]").Should().BeEmpty();
    }

    [Fact]
    public void Nova_guia_no_formulario_preenche_pelo_cadastro_e_mostra_a_pendencia_da_conferencia_sem_marcar_pronta()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=nova]").Click());
        Esperar(t, () => t.FindAll("[data-nova-guia]").Count == 1 && t.FindAll("#ng-paciente").Count == 1);

        EscolherNoChip(t, "ng-tipo", "SP/SADT");
        EscolherNoChip(t, "ng-paciente", "Lucas Henrique Barros");
        Esperar(t, () => t.Find("[data-carteirinha]").TextContent.Contains("do cadastro", StringComparison.Ordinal));
        t.Find("[data-carteirinha]").TextContent.Should().Contain("Carteirinha 0981000012339954");
        t.Find("#ng-convenio").TextContent.Should().Contain("Convênio Fictício A");
        t.Find("#ng-profissional").TextContent.Trim().Should().Be("Escolha quem atendeu", "o profissional não vem do paciente: escolhe-se no cadastro");
        EscolherNoChip(t, "ng-profissional", "Dra. Juliana Martins");

        EscolherNoChip(t, "ng-item-0", "31601014");
        Esperar(t, () => t.FindAll("[data-numero]").Count == 1 && t.FindAll("[data-selo]").Count == 1);
        t.Find("[data-numero]").TextContent.Should().Be("Nº 164", "o rascunho nasce numerado");
        NaFila(t, () => t.Find("[data-porta=TipoDeAtendimento]").Click());
        EscolherNoChip(t, "rs-tipo-atendimento", "Terapia");
        NaFila(t, () => t.Find("[data-acao=salvar-resolucao]").Click());

        Esperar(t, () => t.Find("[data-selo]").TextContent == "2 pendências");
        var faltas = t.FindAll(".conf-item[data-estado=falta]");
        faltas.Select(f => f.QuerySelector("span:nth-child(2)")!.TextContent).Should().Equal(
            "O convênio exige autorização para 31601014: informe a senha da autorização (está no portal)", "Informe a data da autorização (está no portal)");
        var falta = faltas[0];
        falta.QuerySelector("[data-porta=Autorizacao]")!.TextContent.Should().Be("Informar senha e data");
        t.FindAll(".conf-item[data-estado=ok]").Select(i => i.TextContent.Trim()).Should().Contain("Profissional completo").And.Contain("Convênio ativo");
        t.FindAll("[data-acao=salvar-pronta]").Should().BeEmpty("com pendência, só Salvar rascunho");

        // Resolver no lugar: senha e data; a conferência fecha e "Salvar e marcar pronta" aparece
        NaFila(t, () => t.Find("[data-porta=Autorizacao]").Click());
        NaFila(t, () => t.Find("#rs-senha").Input("A7750001"));
        NaFila(t, () => t.Find("#rs-data-aut").Change("11/11/2026"));
        NaFila(t, () => t.Find("[data-acao=salvar-resolucao]").Click());
        Esperar(t, () => t.Find("[data-selo]").TextContent == "sem pendência");
        NaFila(t, () => t.Find("[data-acao=salvar-pronta]").Click());
        Esperar(t, () => Services.GetRequiredService<Notificacoes>().Itens.Count == 1);
        UltimaNotificacao().Should().Be("Guia Nº 164 pronta para baixar");
    }

    [Fact]
    public async Task Trilha_da_guia_nunca_gira_e_pede_a_pessoa_na_etapa_certa()
    {
        var t = Abrir();
        NaLinha(t, 159, ".titulo__nome");
        Esperar(t, () => t.FindAll("[data-trilha-guia]").Count == 1);
        var servico = Services.GetRequiredService<IGuiasNaTela>();
        var id = Guid.Parse(LinhaDa(t, 159).GetAttribute("data-guia")!);
        var detalhe = (await servico.DetalheAsync(id))!;
        var trilha = TrilhaDaGuia.Montar(detalhe, null);
        trilha.Etapas.Select(e => e.Rotulo).Should().Equal("Rascunho", "Pronta para baixar", "Baixada · aguardando pagamento", "Paga");
        trilha.Etapas.Should().NotContain(e => e.Estado == EstadoDaEtapa.Atual, "na guia nada gira");
        trilha.Etapas[1].Should().Match<EtapaDaTrilha>(e => e.Estado == EstadoDaEtapa.Espera && e.Selo == "Precisa de você" && e.Acao!.Id == "resolver");

        var pronta = (await servico.ListarAsync(new FiltroDeGuias(SituacaoDaGuia.Pronta))).Itens[0];
        var t2 = TrilhaDaGuia.Montar((await servico.DetalheAsync(pronta.Id))!, null);
        t2.Etapas[2].Should().Match<EtapaDaTrilha>(e => e.Estado == EstadoDaEtapa.Espera && e.Acao!.Id == "baixar");
        var baixada = (await servico.ListarAsync(new FiltroDeGuias(SituacaoDaGuia.Baixada))).Itens[0];
        var t3 = TrilhaDaGuia.Montar((await servico.DetalheAsync(baixada.Id))!, baixada.VenceEm);
        t3.Etapas[2].Detalhe.Should().MatchRegex(@"^\S+ · a receber · vence \d\d/\d\d$");
        t3.Concluidas.Should().Be(3);
    }

    [Fact]
    public void Menu_do_faturamento_segue_o_prototipo_e_so_o_que_nao_tem_tela_fica_como_fase_2()
    {
        var guias = MenuDoSistema.Todos.Single(i => i.Rotulo == "Guias");
        guias.Fase2.Should().BeFalse();
        guias.Href.Should().Be("faturamento/guias");
        var faturamento = MenuDoSistema.Grupos.Single(g => g.Titulo == "Faturamento").Itens;
        faturamento.Select(i => i.Rotulo).Should().Equal("Painel do faturamento", "Guias", "Autorizações", "Auditoria e lotes", "Glosas e recursos");
        faturamento.Where(i => i.Fase2).Should().BeEmpty("D018: o que ainda não tem tela sai do menu inteiro (nada de \"fase 2\" para o cliente)");
        faturamento.Single(i => i.Rotulo == "Auditoria e lotes").Href.Should().Be("faturamento/lotes", "a tela audita e gera o lote das guias baixadas");
        faturamento.Single(i => i.Rotulo == "Autorizações").Should().Match<ItemDoMenu>(i => i.Href == "faturamento/autorizacoes" && i.ChaveDaContagem == "autorizacoes" && !i.Fase2);
        faturamento.Single(i => i.Rotulo == "Glosas e recursos").Should().Match<ItemDoMenu>(i => i.Href == "faturamento/glosas" && i.ChaveDaContagem == "glosas" && !i.Fase2);
        MenuDoSistema.Todos.Should().NotContain(i => i.Rotulo == "Lotes e glosas", "função que saiu, sai inteira");
    }

    [Fact]
    public void Montagem_do_prazo_e_da_mensagem_da_baixa()
    {
        var hoje = new DateOnly(2026, 11, 12);
        LinhaDaGuia Linha(SituacaoDaGuia s, DateOnly prazo, bool vencido, int? dias) =>
            new(Guid.NewGuid(), 1, TipoDeGuia.Consulta, Guid.NewGuid(), "Convênio Fictício A", "Paciente", hoje.AddDays(-3), new DateOnly(2026, 11, 1), 10m, s, "x", null, null, prazo, dias, vencido);
        GuiasSobreOMotor.Montar(Linha(SituacaoDaGuia.Pronta, hoje.AddDays(3), false, 3), [], null, hoje).Prazo.Should().Be(TomDoPrazo.Perto);
        GuiasSobreOMotor.Montar(Linha(SituacaoDaGuia.Pronta, hoje.AddDays(4), false, 3), [], null, hoje).Prazo.Should().Be(TomDoPrazo.Longe);
        var vencida = GuiasSobreOMotor.Montar(Linha(SituacaoDaGuia.Rascunho, hoje.AddDays(-2), true, 3), ["x"], null, hoje);
        vencida.Should().Match<GuiaNaLista>(g => g.Prazo == TomDoPrazo.Vencido && g.TextoDoPrazo == "prazo de envio venceu em 10/11" && g.Acao == AcaoDaGuia.Resolver);
        GuiasSobreOMotor.Montar(Linha(SituacaoDaGuia.Baixada, hoje, false, null), [], hoje, hoje).Should().Match<GuiaNaLista>(g => g.Prazo == TomDoPrazo.Nenhum && g.Acao == AcaoDaGuia.RegistrarPagamento);
    }

    [Fact]
    public void D048_rascunho_sem_paciente_nem_convenio_mostra_os_erros_de_uma_vez()
    {
        var t = RenderComponent<CDML.Web.Telas.Faturamento.NovaGuia>();
        Esperar(t, () => t.FindAll("[data-acao=salvar-rascunho]").Count == 1);
        t.Find("[data-acao=salvar-rascunho]").HasAttribute("disabled").Should().BeFalse("o botão não fica mudo");
        NaFila(t, () => t.Find("[data-acao=salvar-rascunho]").Click());
        Esperar(t, () => t.FindAll("[data-falha]").Count == 1);
        t.Find("[data-falha]").TextContent.Trim().Should().StartWith("Nada foi gravado. Corrija os");
        t.FindAll("#ng-paciente-erro, #ng-convenio-erro, #ng-profissional-erro").Should().HaveCount(3);
    }

    [Fact]
    public void D049_convenio_antes_do_paciente_diz_o_que_fazer()
    {
        var t = RenderComponent<CDML.Web.Telas.Faturamento.NovaGuia>();
        Esperar(t, () => t.FindAll("#ng-convenio").Count > 0);
        t.Markup.Should().NotContain("O sistema não sabe");
        t.Markup.Should().Contain("Escolha o paciente primeiro");
    }
}
