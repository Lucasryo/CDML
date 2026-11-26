using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace CDML.Testes.Telas;

/// <summary>
/// O fluxo guiado (catálogo de fluxos, 26/11/2026): passo N de M com a barra ou a lista dos passos, o pé com Voltar, Pular e a
/// ação do passo, o fim com Fechar, a próxima ação e Desfazer; e as peças do miolo (sugestão, pílulas, conferidos).
/// </summary>
public class FluxoGuiadoTests : ContextoDasTelas
{
    [Fact]
    public void Abre_no_passo_com_a_barra_o_contexto_e_o_pe_com_voltar_pular_e_a_acao()
    {
        var log = new List<string>();
        var c = RenderComponent<FluxoGuiado>(p => p
            .Add(x => x.Aberto, true).Add(x => x.Id, "agendar").Add(x => x.Titulo, "Agendar")
            .Add(x => x.Passo, 2).Add(x => x.Total, 3).Add(x => x.Contexto, "paciente novo e quando")
            .Add(x => x.Miniatura, "LV")
            .Add(x => x.Rodape, "No passo 3: cobrar agora ou na chegada")
            .Add(x => x.RotuloPrincipal, "Próximo: confirmar")
            .Add(x => x.OnVoltar, () => log.Add("voltar"))
            .Add(x => x.OnPular, () => log.Add("pular"))
            .Add(x => x.OnPrincipal, () => log.Add("principal"))
            .Add(x => x.OnFechar, () => log.Add("fechar"))
            .AddChildContent("<p data-miolo>miolo</p>"));

        var caixa = c.Find("[role=dialog]");
        caixa.ClassList.Should().Contain(["modal--acao", "modal--detalhe", "modal--fluxo"], "o fluxo é o pop-out grande de ação");
        caixa.GetAttribute("data-passo").Should().Be("2");
        caixa.GetAttribute("data-total").Should().Be("3");
        c.Find("#agendar-t").TextContent.Should().Be("Agendar");
        c.Find(".flutua__miniatura").TextContent.Should().Be("LV");
        c.Find("[data-fluxo-onde]").TextContent.Should().Be("Passo 2 de 3 · paciente novo e quando");
        c.Find("[data-fluxo-onde]").GetAttribute("aria-live").Should().Be("polite", "a troca de passo é anunciada");
        c.Find(".passos--largo").GetAttribute("aria-label").Should().Be("2 de 3 passos");
        c.FindAll(".passos--largo .passos__passo--feito").Should().HaveCount(2, "o passo de agora já conta na barra");
        c.Find("[data-miolo]").TextContent.Should().Be("miolo");
        c.Find("[data-fluxo-quem]").TextContent.Should().Be("No passo 3: cobrar agora ou na chegada");
        c.FindAll("[data-fluxo-trilha]").Should().BeEmpty("sem a lista de passos, vale a barra");

        c.Find(".flutua__pe .botao--principal").TextContent.Trim().Should().Be("Próximo: confirmar");
        c.FindAll(".flutua__pe .botao--principal").Should().HaveCount(1, "uma ação cheia por vista");
        c.Find("[data-acao=fluxo-voltar]").Click();
        c.Find("[data-acao=fluxo-pular]").Click();
        c.Find("[data-acao=fluxo-principal]").Click();
        c.Find(".sobreposto").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        log.Should().Equal("voltar", "pular", "principal", "fechar");
    }

    [Fact]
    public void No_primeiro_passo_nao_ha_voltar_sem_pular_nao_ha_pular_e_a_acao_desligada_diz_por_que()
    {
        var c = RenderComponent<FluxoGuiado>(p => p
            .Add(x => x.Aberto, true).Add(x => x.Titulo, "Agendar").Add(x => x.Passo, 1).Add(x => x.Total, 3)
            .Add(x => x.RotuloPrincipal, "Próximo").Add(x => x.PrincipalDesabilitado, true).Add(x => x.MotivoDesabilitado, "Escolha o horário")
            .Add(x => x.OnVoltar, () => { }).Add(x => x.OnPrincipal, () => { }));

        c.FindAll("[data-acao=fluxo-voltar]").Should().BeEmpty("não há para onde voltar");
        c.FindAll("[data-acao=fluxo-pular]").Should().BeEmpty("Pular só existe quando a tela deixa adiar");
        c.Find("[data-acao=fluxo-principal]").HasAttribute("disabled").Should().BeTrue();
        c.Find("[data-motivo-do-botao]").TextContent.Should().Be("Escolha o horário", "o motivo fica à vista, não só no title");
        c.FindAll("[data-fluxo-onde] span").Should().HaveCount(1, "sem contexto, só o passo");
    }

    [Fact]
    public void Com_a_lista_de_passos_mostra_feito_agora_e_pulado_e_leva_ao_passo_clicado()
    {
        var foiPara = 0;
        IReadOnlyList<PassoDoFluxo> passos =
        [
            new("clinica", "Dados da clínica", SituacaoNoFluxo.Feito),
            new("profissionais", "Profissionais", SituacaoNoFluxo.Feito),
            new("grade", "Grade da agenda"),
            new("pix", "Chave PIX", SituacaoNoFluxo.Pulado),
        ];
        var c = RenderComponent<FluxoGuiado>(p => p
            .Add(x => x.Aberto, true).Add(x => x.Titulo, "Termine a configuração").Add(x => x.Passo, 3)
            .Add(x => x.Passos, passos).Add(x => x.Contexto, "Grade da agenda")
            .Add(x => x.OnIrPara, n => foiPara = n));

        c.Find("[data-fluxo-onde]").TextContent.Should().StartWith("Passo 3 de 4");
        c.FindAll(".passos--largo").Should().BeEmpty("a lista substitui a barra");
        c.Find(".fluxo").ClassList.Should().Contain("fluxo--trilha");
        var itens = c.FindAll("[data-fluxo-trilha] li");
        itens.Select(i => i.ClassList.Single(k => k.StartsWith("fluxo__etapa--", StringComparison.Ordinal)))
            .Should().Equal("fluxo__etapa--feito", "fluxo__etapa--feito", "fluxo__etapa--agora", "fluxo__etapa--pulado");
        itens[2].GetAttribute("aria-current").Should().Be("step");
        itens[2].QuerySelector("button").Should().BeNull("o passo aberto não é botão");
        itens[0].QuerySelector(".fluxo__marca .icone").Should().NotBeNull("feito leva o visto, não o número");
        itens[2].QuerySelector(".fluxo__marca")!.TextContent.Should().Be("3");
        itens[3].QuerySelector("button")!.GetAttribute("aria-label").Should().Be("4. Chave PIX, pulado, ainda falta", "pular só adia");

        c.Find("[data-passo-do-fluxo=profissionais] button").Click();
        foiPara.Should().Be(2);
    }

    [Fact]
    public void A_lista_sem_ir_para_so_mostra()
    {
        var c = RenderComponent<FluxoGuiado>(p => p
            .Add(x => x.Aberto, true).Add(x => x.Titulo, "Termine").Add(x => x.Passo, 1)
            .Add(x => x.Passos, new[] { new PassoDoFluxo("a", "A"), new PassoDoFluxo("b", "B") }));

        c.FindAll("[data-fluxo-trilha] button").Should().BeEmpty();
        c.Find("[data-passo-do-fluxo=b] .fluxo__etapa-ir").GetAttribute("aria-label").Should().Be("2. B, falta");
    }

    [Fact]
    public void Concluido_enche_a_barra_troca_o_pe_por_fechar_e_a_proxima_acao_e_deixa_desfazer()
    {
        var log = new List<string>();
        var c = RenderComponent<FluxoGuiado>(p => p
            .Add(x => x.Aberto, true).Add(x => x.Titulo, "Pronto: Hugo Brandão Siqueira na sala de espera")
            .Add(x => x.Passo, 3).Add(x => x.Total, 3).Add(x => x.Concluido, true)
            .Add(x => x.Rodape, "Lançado por Camila Rodrigues · Caixa da recepção")
            .Add(x => x.RotuloPrincipal, "Próximo paciente").Add(x => x.RotuloDesfazer, "Desfazer a chegada (até 5 min)")
            .Add(x => x.OnVoltar, () => log.Add("voltar")).Add(x => x.OnPular, () => log.Add("pular"))
            .Add(x => x.OnPrincipal, () => log.Add("proximo")).Add(x => x.OnFechar, () => log.Add("fechar"))
            .Add(x => x.OnDesfazer, () => log.Add("desfazer")));

        c.Find("[role=dialog]").GetAttribute("data-concluido").Should().Be("true");
        c.FindAll(".passos--largo .passos__passo--feito").Should().HaveCount(3);
        c.FindAll("[data-acao=fluxo-voltar]").Should().BeEmpty("depois de feito, não se volta: desfaz-se");
        c.FindAll("[data-acao=fluxo-pular]").Should().BeEmpty();
        c.Find("[data-acao=fluxo-desfazer]").TextContent.Trim().Should().Be("Desfazer a chegada (até 5 min)");

        c.Find("[data-acao=fluxo-desfazer]").Click();
        c.Find("[data-acao=fluxo-fechar]").Click();
        c.Find("[data-acao=fluxo-principal]").Click();
        log.Should().Equal("desfazer", "fechar", "proximo");
    }

    [Fact]
    public void Sem_desfazer_da_tela_nao_aparece_desfazer_e_nada_aparece_fechado()
    {
        var c = RenderComponent<FluxoGuiado>(p => p.Add(x => x.Aberto, true).Add(x => x.Titulo, "Pronto").Add(x => x.Concluido, true));
        c.FindAll("[data-acao=fluxo-desfazer]").Should().BeEmpty("passado o prazo, a tela tira o Desfazer");

        c.SetParametersAndRender(p => p.Add(x => x.Aberto, false));
        c.FindAll("[role=dialog]").Should().BeEmpty();
    }

    [Fact]
    public void Com_lado_o_miolo_vai_em_duas_colunas_com_o_resumo_ao_vivo()
    {
        var c = RenderComponent<FluxoGuiado>(p => p
            .Add(x => x.Aberto, true).Add(x => x.Titulo, "Agendar")
            .Add(x => x.Lado, (RenderFragment)(b =>
            {
                b.OpenComponent<ResumoDaAcao>(0);
                b.AddAttribute(1, nameof(ResumoDaAcao.ChildContent), (RenderFragment)(r =>
                {
                    r.OpenComponent<LinhaDoResumo>(0);
                    r.AddAttribute(1, nameof(LinhaDoResumo.Rotulo), "Particular");
                    r.AddAttribute(2, nameof(LinhaDoResumo.Forte), true);
                    r.AddAttribute(3, nameof(LinhaDoResumo.ChildContent), (RenderFragment)(t => t.AddContent(0, "R$ 280,00")));
                    r.CloseComponent();
                }));
                b.CloseComponent();
            })));

        c.Find(".fluxo").ClassList.Should().Contain("fluxo--lado");
        c.Find("[data-fluxo-lado] [data-resumo-acao]").GetAttribute("aria-live").Should().Be("polite");
        c.Find("[data-fluxo-lado] .resumo-acao__linha--forte dd").TextContent.Should().Be("R$ 280,00");
    }

    [Fact]
    public void Pilulas_marcam_a_escolhida_com_visto_e_aria_pressed_e_devolvem_o_valor()
    {
        string? escolhido = null;
        var c = RenderComponent<PilulasDoFluxo>(p => p
            .Add(x => x.Id, "dia").Add(x => x.Rotulo, "Ou escolha").Add(x => x.Escolhido, "27/11")
            .Add(x => x.Itens, new[] { new Opcao("27/11", "Amanhã, 27/11"), new Opcao("28/11", "Sex, 28/11") })
            .Add(x => x.OnEscolher, v => escolhido = v));

        c.Find("[data-fluxo-pilulas=dia]").GetAttribute("aria-labelledby").Should().Be("dia-r");
        c.Find("#dia-r").TextContent.Should().Be("Ou escolha");
        var pilulas = c.FindAll(".fluxo-pilula");
        pilulas[0].GetAttribute("aria-pressed").Should().Be("true");
        pilulas[0].QuerySelector(".icone").Should().NotBeNull("escolhida leva o visto: estado nunca só por cor");
        pilulas[1].GetAttribute("aria-pressed").Should().Be("false");
        pilulas[1].QuerySelector(".icone").Should().BeNull();

        pilulas[1].Click();
        escolhido.Should().Be("28/11");
    }

    [Fact]
    public void Pilulas_de_atalho_nao_tem_estado_e_as_pequenas_tem_a_classe_propria()
    {
        var c = RenderComponent<PilulasDoFluxo>(p => p
            .Add(x => x.Id, "prof").Add(x => x.Rotulo, "Profissionais mais marcados hoje:").Add(x => x.SoAplica, true).Add(x => x.Pequenas, true)
            .Add(x => x.Escolhido, "livia").Add(x => x.Itens, new[] { new Opcao("livia", "Dra. Lívia Moraes") }));

        c.Find(".fluxo-pilulas").ClassList.Should().Contain("fluxo-pilulas--pequenas");
        c.Find(".fluxo-pilula").HasAttribute("aria-pressed").Should().BeFalse("atalho preenche, não fica marcado");
        c.FindAll(".fluxo-pilula .icone").Should().BeEmpty();
    }

    [Fact]
    public void Pilula_leva_o_selo_do_aviso_pelo_valor()
    {
        var c = RenderComponent<PilulasDoFluxo>(p => p
            .Add(x => x.Id, "sessoes").Add(x => x.RotuloAcessivel, "As 10 sessões")
            .Add(x => x.Itens, new[] { new Opcao("2026-12-23", "Ter 23/12"), new Opcao("2026-12-25", "Qui 25/12") })
            .Add(x => x.Selos, new Dictionary<string, string> { ["2026-12-25"] = "feriado" }));

        c.Find("[data-fluxo-pilulas=sessoes]").GetAttribute("aria-label").Should().Be("As 10 sessões");
        c.Find("[data-valor='2026-12-23']").QuerySelector(".selo").Should().BeNull();
        c.Find("[data-valor='2026-12-25'] .selo").TextContent.Trim().Should().Be("feriado");
    }

    [Fact]
    public void Pilulas_so_de_leitura_nao_sao_botao()
    {
        var c = RenderComponent<PilulasDoFluxo>(p => p
            .Add(x => x.Id, "sessoes").Add(x => x.Rotulo, "As 2 sessões").Add(x => x.SoLeitura, true)
            .Add(x => x.Itens, new[] { new Opcao("a", "Ter 02/12"), new Opcao("b", "Qui 25/12") })
            .Add(x => x.Selos, new Dictionary<string, string> { ["b"] = "feriado" }));

        c.FindAll("button").Should().BeEmpty("pílula que é botão faz algo; esta só mostra");
        c.FindAll(".fluxo-pilula--leitura").Should().HaveCount(2);
        c.Find("[data-valor=b] .selo").TextContent.Trim().Should().Be("feriado");
    }

    [Fact]
    public void Sugestao_mostra_o_dado_em_destaque_e_usa_com_um_clique()
    {
        var usou = false;
        var c = RenderComponent<SugestaoDoFluxo>(p => p
            .Add(x => x.Rotulo, "Próxima ação sugerida:").Add(x => x.RotuloDaAcao, "Vender pacote").Add(x => x.AcaoId, "vender-pacote")
            .Add(x => x.OnAcao, () => usou = true)
            .AddChildContent("é a 3ª sessão no mês."));

        c.Find(".fluxo-sugestao__texto strong").TextContent.Trim().Should().Be("Próxima ação sugerida:");
        c.Find(".fluxo-sugestao__texto").TextContent.Should().Be("Próxima ação sugerida: é a 3ª sessão no mês.");
        c.Find("[data-acao=vender-pacote]").ClassList.Should().Contain("botao--principal");
        c.Find("[data-acao=vender-pacote]").Click();
        usou.Should().BeTrue();
    }

    [Fact]
    public void Conferidos_dizem_o_estado_em_texto_e_avisam_quando_mudam()
    {
        var c = RenderComponent<ConferidosDoFluxo>(p => p.Add(x => x.Itens, new[]
        {
            new ItemConferido("CPF confere", "(dígitos válidos)"),
            new ItemConferido("Já existe Laura Vieira Campos, 14/03/1991", "abra o cadastro dela", Ok: false),
        }));

        var lista = c.Find("[data-fluxo-conferidos]");
        lista.GetAttribute("aria-live").Should().Be("polite");
        var itens = c.FindAll(".fluxo-conferidos__item");
        itens[0].GetAttribute("data-ok").Should().Be("true");
        itens[0].TextContent.Trim().Should().Be("Conferido: CPF confere (dígitos válidos)");
        itens[1].ClassList.Should().Contain("fluxo-conferidos__item--nao");
        itens[1].TextContent.Trim().Should().StartWith("Atenção: Já existe");

        c.SetParametersAndRender(p => p.Add(x => x.Itens, Array.Empty<ItemConferido>()).Add(x => x.Vivo, false));
        c.FindAll("[data-fluxo-conferidos]").Should().BeEmpty("sem nada conferido, não sobra lista vazia");
    }
}
