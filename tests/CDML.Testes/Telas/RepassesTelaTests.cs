using Bunit;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;
using Tela = CDML.Web.Telas.Financeiro.Repasses;

namespace CDML.Testes.Telas;

/// <summary>
/// A tela Repasses sobre a prévia (dados inventados; hoje é 12/11/2026, a competência de partida é outubro): lista,
/// detalhe com de onde veio cada valor, fechar, regras, permissões e os três estados.
/// </summary>
public class RepassesTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Tela> Abrir()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-profissional]").Count > 0);
        return t;
    }

    /// <summary>Telas grandes (decisão do dono, 19/11): a lista ocupa a largura toda; clicar no profissional abre o pop-out grande.</summary>
    private static void AbrirProfissional(IRenderedComponent<Tela> t, string nome)
    {
        NaFila(t, () => t.Find($"[data-profissional='{nome}']").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=repasse-do-profissional] h2").Count == 1 && t.Find("[data-flutuante=repasse-do-profissional] h2").TextContent == nome
            && t.FindAll("[data-detalhe] [data-regra]").Count == 1);
    }

    private static string Linha(IRenderedFragment t, string nome) => Texto(t.Find($"[data-linha-profissional='{nome}']"));

    private static string Texto(AngleSharp.Dom.IElement e) => System.Text.RegularExpressions.Regex.Replace(e.TextContent, @"\s+", " ").Trim();

    [Fact]
    public void Abre_na_competencia_que_ja_da_para_fechar_com_indicadores_profissionais_e_selos()
    {
        var t = Abrir();

        t.Find("h1").TextContent.Should().Be("Repasses");
        t.Find("#repasses-mes option[selected]").TextContent.Should().Be("Outubro de 2026");
        t.FindAll(".indicador").Select(Texto).Should().Equal(
            "Repasse de outubro de 2026 R$14.746,683 profissionais",
            "A fechar R$12.056,682 profissionais",
            "Fechado, a pagar R$2.690,00vence em 20/11/2026",
            "Fica para o próximo R$2.940,5014 guias ainda não pagas pelo convênio");
        t.FindAll("[data-linha-profissional]").Select(Texto).Should().Equal(
            "RMDr. Rafael MouraUrologia 93 R$810,00 R$6.101,68 R$6.911,68 A fechar",
            "HPDra. Helena PradoClínica geral 67 R$630,00 R$4.515,00 R$5.145,00 A fechar",
            "BTBruna TeixeiraPsicologia 38 R$450,00 R$2.240,00 R$2.690,00 Fechado");
        t.FindAll("[data-flutuante=repasse-do-profissional]").Should().BeEmpty("o detalhe abre só no clique");
        t.FindAll(".botao--principal").Should().BeEmpty("na lista não há ação principal: ela está no pé do pop-out do profissional");
    }

    /// <summary>
    /// G21 (Bot Gerente, 19/11): a coluna "Particular" mostrava a parte do profissional e parecia a produção; a linha não abria
    /// o detalhe. Agora o cabeçalho diz que é repasse, o detalhe mostra o produzido e a linha inteira abre o pop-out.
    /// </summary>
    [Fact]
    public void Colunas_dizem_que_sao_repasse_o_detalhe_mostra_o_produzido_e_a_linha_abre_o_detalhe()
    {
        var t = Abrir();
        t.FindAll("[data-profissionais] thead th").Select(th => th.TextContent).Should().Equal(
            "Profissional", "Atendimentos", "Repasse do particular", "Repasse do convênio", "Repasse total", "Situação");

        NaFila(t, () => t.Find("[data-linha-profissional='Dr. Rafael Moura'] td.num").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=repasse-do-profissional] h2").Count == 1 && t.FindAll("[data-detalhe] [data-regra]").Count == 1);
        var particular = t.FindAll("[data-detalhe] .indicador").Single(i => i.TextContent.Contains("Repasse do particular", StringComparison.Ordinal));
        Texto(particular).Should().MatchRegex(@"sobre R\$\s?[\d.]+,\d{2} produzidos");
    }

    [Fact]
    public void Detalhe_diz_a_regra_em_frase_de_onde_veio_cada_valor_o_que_ficou_de_fora_e_o_total()
    {
        var t = Abrir();
        AbrirProfissional(t, "Dr. Rafael Moura");

        t.Find("[data-flutuante=repasse-do-profissional]").ClassList.Should().Contain("modal--acao").And.Contain("modal--detalhe");
        t.Find("[data-flutuante=repasse-do-profissional] .flutua__miniatura").TextContent.Should().Be("RM");
        var d = t.Find("[data-detalhe]");
        d.QuerySelector("[data-regra]")!.TextContent.Should().Be("Regras vigentes: 50% do líquido do particular; 60% do recebido nos convênios; Eletrocardiograma: 40% do recebido nos convênios.");
        d.QuerySelectorAll("[data-producao] tbody tr").Should().HaveCount(10, "8 consultas particulares e 2 sessões de pacote, cada uma com a data e o paciente");
        Texto(d.QuerySelector("[data-producao] tbody tr")!).Should().MatchRegex(@"^\d{2} \w+ Consulta particular.+ · recibo .+R\$180,00 50% do líquido do particular R\$90,00$");
        d.QuerySelectorAll("[data-origens] thead th").Select(th => th.TextContent).Should().Equal("Convênio", "Base", "Regra", "Repasse");
        d.QuerySelectorAll("[data-origens] tbody tr").Select(Texto).Should().Equal(
            "Consulta em consultórioConvênio Fictício A · 38 guias R$ 5.412,80recebido 60% R$ 3.247,68",
            "Consulta em consultórioConvênio Fictício B · 22 guias R$ 3.300,00recebido 60% R$ 1.980,00",
            "EletrocardiogramaConvênio Fictício A · 23 guias R$ 2.185,00recebido 40% R$ 874,00");
        d.QuerySelector("[data-fora]")!.TextContent.Should().Contain("R$ 2.940,50 em 14 guias ainda não foram pagos pelo convênio. Entram no repasse do mês em que o convênio pagar.");
        Texto(d.QuerySelector("[data-total]")!).Should().Be("R$6.911,68");
        Texto(d.QuerySelector("[data-total-particular]")!).Should().Be("R$810,00");

        NaFila(t, () => t.Find("[data-flutuante=repasse-do-profissional] .flutua__pe button:not([data-mais-acoes])").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=repasse-do-profissional]").Count == 0);
        AbrirProfissional(t, "Bruna Teixeira");
        var fechado = t.Find("[data-fechado]");
        fechado.TextContent.Should().Contain("Fechado por").And.Contain("A conta a pagar foi gerada, com vencimento em 20/11/2026").And.Contain("até o pagamento ser registrado");
        fechado.QuerySelector("a[href=pagar]").Should().NotBeNull("o fechado leva à conta a pagar");
        t.FindAll("[data-acao=fechar-repasse]").Should().BeEmpty("repasse fechado não se fecha de novo");
        t.Find("[data-origens] tbody").TextContent.Should().Contain("R$ 70,00 por procedimento").And.Contain("faturado");
    }

    [Fact]
    public void Fechar_pede_o_vencimento_junto_do_campo_confirma_fica_ocupado_e_gera_a_conta_a_pagar()
    {
        var t = Abrir();
        AbrirProfissional(t, "Dr. Rafael Moura");
        var camada = RenderComponent<CamadaDeDialogos>();

        t.Find("[data-acao=fechar-repasse]").Click();
        Esperar(t, () => t.FindAll("#rp-vencimento-erro").Count == 1);
        t.Find("#rp-vencimento-erro").TextContent.Should().Be("Informe o vencimento da conta a pagar.");
        Services.GetRequiredService<Dialogos>().Atual.Should().BeNull("sem vencimento não há o que confirmar");

        t.Find("#rp-vencimento").Change("01/11/2026");
        t.Find("[data-acao=fechar-repasse]").Click();
        camada.WaitForElement("[data-sim]").Click();
        Esperar(t, () => t.FindAll("#rp-vencimento-erro").Count == 1 && t.Find("#rp-vencimento-erro").TextContent.Contains("antes de hoje", StringComparison.Ordinal));
        Linha(t, "Dr. Rafael Moura").Should().Contain("A fechar", "a recusa não fecha nada");

        t.Find("#rp-vencimento").Change("25/11/2026");
        t.Find("[data-acao=fechar-repasse]").Click();
        Esperar(t, () => Services.GetRequiredService<Dialogos>().Atual is not null);
        var pergunta = Services.GetRequiredService<Dialogos>().Atual!;
        pergunta.Titulo.Should().Be("Fechar o repasse de outubro de 2026 de Dr. Rafael Moura");
        pergunta.Perigo.Should().BeTrue("fechar o repasse não tem volta sem estorno: a pergunta é de perigo, com o foco em Cancelar");
        pergunta.Texto.Replace('\u00a0', ' ').Should().Be("Gera a conta a pagar de R$ 6.911,68, com vencimento em 25/11/2026. Depois de fechado, o repasse não muda.");
        var botao = t.Find("[data-acao=fechar-repasse]");
        botao.GetAttribute("aria-busy").Should().Be("true", "enquanto roda, o botão fica ocupado");
        botao.GetAttribute("aria-disabled").Should().Be("true", "duplo clique não fecha duas vezes (o 2º clique é barrado; lição 37)");
        camada.WaitForElement("[data-sim]").Click();

        Esperar(t, () => t.FindAll("[data-fechado]").Count == 1);
        t.Find("[data-fechado]").TextContent.Should().Contain("com vencimento em 25/11/2026");
        t.FindAll("[data-acao=fechar-repasse]").Should().BeEmpty();
        Linha(t, "Dr. Rafael Moura").Should().Contain("Fechado");
        t.FindAll(".indicador").Select(Texto).Should().Contain(["A fechar R$5.145,001 profissional", "Fechado, a pagar R$9.601,68vence em 20/11/2026", "Fica para o próximo R$0,000 guias ainda não pagas pelo convênio"]);
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto == "Repasse fechado. A conta a pagar foi gerada.");
    }

    [Fact]
    public void Estornar_e_acao_secundaria_pede_o_motivo_junto_do_campo_e_o_profissional_volta_a_fechar_com_o_estornado_a_vista()
    {
        var t = Abrir();
        AbrirProfissional(t, "Dr. Rafael Moura");
        t.FindAll("[data-acao=estornar-fechamento]").Should().BeEmpty("quem está a fechar não tem o que estornar");
        NaFila(t, () => t.Find("[data-flutuante=repasse-do-profissional] .flutua__pe button:not([data-mais-acoes])").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=repasse-do-profissional]").Count == 0);
        AbrirProfissional(t, "Bruna Teixeira");
        var estornar = t.Find("[data-acao=estornar-fechamento]");
        estornar.ClassList.Should().Contain("botao--perigo-texto").And.NotContain("botao--principal", "estornar nunca é o botão principal");
        t.FindAll("[data-estornados]").Should().BeEmpty();

        estornar.Click();
        Esperar(t, () => t.FindAll("#es-motivo").Count == 1);
        t.Find("[data-flutuante=estornar]").TextContent.Should().Contain("Estornar o fechamento de outubro de 2026").And.Contain("A conta a pagar gerada é cancelada junto");
        t.Find("[data-acao=confirmar-estorno]").Click();
        Esperar(t, () => t.FindAll("#es-motivo-erro").Count == 1);
        t.Find("#es-motivo-erro").TextContent.Should().Be("Diga o motivo do estorno: fica na trilha, junto do fechamento.");
        Linha(t, "Bruna Teixeira").Should().Contain("Fechado", "sem motivo nada é estornado");

        t.Find("#es-motivo").Input("Valor por sessão cadastrado errado");
        t.Find("[data-acao=confirmar-estorno]").Click();
        Esperar(t, () => t.FindAll("#es-motivo").Count == 0 && t.FindAll("[data-estornados]").Count == 1);

        Linha(t, "Bruna Teixeira").Should().Contain("A fechar");
        t.FindAll("[data-fechado], [data-acao=estornar-fechamento]").Should().BeEmpty();
        t.FindAll("[data-acao=fechar-repasse]").Should().ContainSingle("estornado, o repasse volta a poder ser fechado");
        Texto(t.Find("[data-estornados]")).Should().StartWith("Fechamento estornado Estornado Fechamento de R$ 2.690,00, feito por")
            .And.Contain("em 06/11/2026, estornado por").And.Contain("em 12/11/2026 às 10:00. Motivo: Valor por sessão cadastrado errado");
        t.FindAll(".indicador").Select(Texto).Should().Contain(["A fechar R$14.746,683 profissionais", "Fechado, a pagar R$0,00nenhuma conta em aberto"]);
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto == "Fechamento estornado. A conta a pagar foi cancelada e o repasse voltou a fechar.");
    }

    [Fact]
    public void Recusa_do_estorno_sem_campo_aparece_em_frase_no_dialogo_que_fica_aberto()
    {
        var falso = new RepassesComContaPaga();
        Services.AddSingleton<IRepasses>(falso);
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-profissional]").Count > 0);
        NaFila(t, () => t.Find("[data-profissional]").Click());
        Esperar(t, () => t.FindAll("[data-fechado]").Count == 1);

        t.Find("[data-acao=estornar-fechamento]").Click();
        Esperar(t, () => t.FindAll("#es-motivo").Count == 1);
        t.Find("#es-motivo").Input("Fechado no profissional errado");
        t.Find("[data-acao=confirmar-estorno]").Click();
        Esperar(t, () => t.FindAll("[data-recusa-estorno]").Count == 1);
        Texto(t.Find("[data-recusa-estorno]")).Should().Be("A conta a pagar deste repasse já tem pagamento registrado (R$ 54,00): estorne o pagamento em Contas a pagar e depois estorne o fechamento.");
        falso.Estornos.Should().Equal((RepassesComContaPaga.Fechamento, "Fechado no profissional errado"));
        t.FindAll("#es-motivo").Should().ContainSingle("o diálogo fica aberto com a recusa");
        t.FindAll("[data-fechado]").Should().ContainSingle();
    }

    [Fact]
    public void Quem_so_ve_nao_recebe_a_acao_de_estornar()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SoVe());
        var t = Abrir();
        AbrirProfissional(t, "Bruna Teixeira");
        Esperar(t, () => t.FindAll("[data-fechado]").Count == 1);

        t.FindAll("[data-acao=estornar-fechamento]").Should().BeEmpty();
        t.Find("[data-fechado] a[href=pagar]").Should().NotBeNull();
    }

    [Fact]
    public void Cancelar_a_confirmacao_nao_fecha_nada()
    {
        var t = Abrir();
        AbrirProfissional(t, "Dr. Rafael Moura");
        var camada = RenderComponent<CamadaDeDialogos>();
        t.Find("#rp-vencimento").Change("25/11/2026");
        t.Find("[data-acao=fechar-repasse]").Click();
        camada.WaitForElement("[data-nao]").Click();

        Esperar(t, () => t.Find("[data-acao=fechar-repasse]").GetAttribute("aria-busy") is null);
        t.FindAll("[data-fechado]").Should().BeEmpty();
        Linha(t, "Dr. Rafael Moura").Should().Contain("A fechar");
    }

    [Fact]
    public void Carregando_vazio_e_falha_tem_caras_diferentes()
    {
        var t = RenderComponent<Tela>();
        t.FindAll("[data-estado=carregando]").Should().ContainSingle("antes de a competência chegar, a tela mostra que está calculando");
        t.Markup.Should().Contain("Calculando os repasses…");
        t.FindAll("[data-estado=vazio], [data-estado=falha]").Should().BeEmpty();
        Esperar(t, () => t.FindAll("[data-profissional]").Count > 0);

        t.Find("#repasses-mes").Change("2026-09");
        Esperar(t, () => t.FindAll("[data-estado=vazio]").Count == 1);
        t.Find("[data-estado=vazio] h2").TextContent.Should().Be("Nenhum repasse em setembro de 2026");
        t.FindAll("[data-estado=falha], [data-profissional]").Should().BeEmpty();
        t.FindAll(".indicador").Should().HaveCount(4, "o vazio mostra os indicadores zerados, não some com a tela");
    }

    [Fact]
    public void Falha_de_leitura_diz_que_nada_foi_alterado_e_deixa_tentar_de_novo()
    {
        var falho = new RepassesQueFalham();
        Services.AddSingleton<IRepasses>(falho);
        var t = RenderComponent<Tela>();

        Esperar(t, () => t.FindAll("[data-estado=falha]").Count == 1);
        t.Find("[data-estado=falha] h2").TextContent.Should().Be("Falha ao calcular os repasses");
        t.Find("[data-estado=falha]").TextContent.Should().Contain("Nada foi fechado nem alterado.");
        t.FindAll("[data-estado=vazio], [data-profissional]").Should().BeEmpty("não consegui ler não se parece com não há nada");

        falho.Falhar = false;
        t.Find("[data-estado=falha] button").Click();
        Esperar(t, () => t.FindAll("[data-estado=vazio]").Count == 1);
    }

    [Fact]
    public void Regras_listam_incluem_com_a_recusa_junto_do_campo_e_encerram_com_data()
    {
        var t = Abrir();
        t.Find("#aba-regras").Click();
        Esperar(t, () => t.FindAll("[data-regra-de]").Count == 7);
        t.FindAll("tbody tr").Select(Texto).Should().Contain("Dr. Rafael Moura 40% do recebido nos convêniosEletrocardiograma Vigentedesde 01/08/2025 Encerrar");
        t.FindAll(".botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Nova regra");
        t.FindAll("#repasses-mes").Should().BeEmpty("a competência é da outra visão");

        t.Find("[data-filtro-encerradas]").Change(true);
        Esperar(t, () => t.FindAll("[data-regra-de]").Count == 8);
        t.FindAll("tbody tr").Select(Texto).Should().Contain("Dra. Helena Prado 45% do faturado nos convêniosTodos os atendimentos Encerrada01/08/2024 a 31/07/2025");

        t.Find("[data-acao=nova-regra]").Click();
        Esperar(t, () => t.FindAll("#rg-profissional").Count == 1);
        t.Find("[data-acao=salvar-regra]").Click();
        Esperar(t, () => t.FindAll("#rg-profissional-erro").Count == 1);
        t.Find("#rg-profissional-erro").TextContent.Should().Be("Escolha o profissional.");
        t.Find("#rg-valor-erro").TextContent.Should().Be("Informe o percentual, como 60 ou 37,5.");
        t.Find("#rg-base-erro").TextContent.Should().Be("Escolha se o repasse é sobre o faturado ou sobre o recebido.");
        t.Find("#rg-de-erro").TextContent.Should().Be("Informe a partir de quando a regra vale.");

        // Profissional e procedimento no pop-out de escolha (padroes-de-ux §1), como a pessoa: abre o campo e clica na opção.
        t.Find("#rg-profissional").Click();
        t.FindAll("[data-escolha-popout=rg-profissional] [role=option]").First(o => o.TextContent.Contains("Bruna Teixeira", StringComparison.Ordinal)).Click();
        t.Find("#rg-procedimento").Click();
        t.Find("[data-escolha-popout=rg-procedimento] [data-opcao='10101012']").Click();
        t.Find("#rg-valor").Input("120");
        t.Find($"#rg-base-{nameof(BaseDoRepasse.Recebido)}").Click();
        t.Find("#rg-de").Change("01/12/2026");
        t.Find("[data-acao=salvar-regra]").Click();
        Esperar(t, () => t.FindAll("#rg-valor-erro").Count == 1 && t.FindAll("#rg-profissional-erro").Count == 0);
        t.Find("#rg-valor-erro").TextContent.Should().Be("O percentual de repasse vai até 100%.");

        t.Find("#rg-valor").Input("37,5");
        t.Find("[data-acao=salvar-regra]").Click();
        Esperar(t, () => t.FindAll("[data-regra-de]").Count == 9);
        t.FindAll("#rg-profissional").Should().BeEmpty("o formulário fecha depois de salvar");
        t.FindAll("tbody tr").Select(Texto).Should().Contain("Bruna Teixeira 37,5% do recebido nos convênios e do líquido no particularConsulta em consultório Ainda não valedesde 01/12/2026 Encerrar");
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto == "Regra de repasse cadastrada.");

        var linha = t.FindAll("tbody tr").First(tr => Texto(tr).StartsWith("Dra. Helena Prado 50% do faturado nos convênios", StringComparison.Ordinal));
        linha.QuerySelector("[data-acao=encerrar-regra]")!.Click();
        Esperar(t, () => t.FindAll("#re-ate").Count == 1);
        t.Find("[data-acao=confirmar-encerrar]").Click();
        Esperar(t, () => t.FindAll("#re-ate-erro").Count == 1);
        t.Find("#re-ate-erro").TextContent.Should().Be("Informe o último dia em que a regra vale.");
        t.Find("#re-ate").Change("30/11/2026");
        t.Find("[data-acao=confirmar-encerrar]").Click();
        Esperar(t, () => t.FindAll("#re-ate").Count == 0);
        t.FindAll("tbody tr").Select(Texto).Should().Contain("Dra. Helena Prado 50% do faturado nos convêniosTodos os atendimentos Vigente01/08/2025 a 30/11/2026", "regra encerrada não some: fica com a data e sem a ação");
    }

    [Fact]
    public void Demonstrativo_A4_mostra_de_onde_veio_cada_valor_e_diz_que_e_previa()
    {
        var t = Abrir();
        AbrirProfissional(t, "Dr. Rafael Moura");
        NaFila(t, () => t.Find("[data-acao=abrir-demonstrativo]").Click());
        Esperar(t, () => t.FindAll("[data-demonstrativo]").Count == 1);
        var folha = t.Find("[data-demonstrativo]");
        folha.QuerySelector("[data-dem-situacao]")!.TextContent.Should().StartWith("Prévia:");
        folha.QuerySelector("[data-dem-convenio]")!.TextContent.Should().Contain("Eletrocardiograma").And.Contain("Convênio Fictício A");
        folha.QuerySelectorAll("[data-dem-particular] tbody tr").Should().NotBeEmpty();
        folha.QuerySelector("[data-dem-fora]")!.TextContent.Should().Contain("14 guias");
        folha.QuerySelector("[data-dem-regra]")!.TextContent.Should().Contain("Eletrocardiograma");
        // B35: o valor da base e a palavra "recebido"/"faturado" não encostam ("R$ 5.412,80recebido"): a palavra vai numa linha
        // própria, embaixo do valor, como no detalhe do repasse.
        var bases = folha.QuerySelectorAll("[data-dem-base]");
        bases.Should().NotBeEmpty();
        bases.Should().AllSatisfy(b =>
        {
            b.Children.Should().HaveCount(2);
            Texto(b.Children[0]).Should().MatchRegex(@"^R\$\s?[\d.]+,\d{2}$");
            b.Children[1].ClassList.Should().Contain("celula__sub");
            b.Children[1].TextContent.Should().BeOneOf("recebido", "faturado");
        });
        // Nunca pop-out sobre pop-out: a folha abre NO LUGAR do repasse do profissional, no mesmo pop-out.
        t.FindAll(".sobreposto").Should().ContainSingle("o demonstrativo abre no lugar do repasse, não num 2º pop-out");
        t.Find("[data-flutuante=repasse-do-profissional] [data-no-lugar=demonstrativo]").Should().NotBeNull();

        NaFila(t, () => t.Find("[data-no-lugar=demonstrativo] [data-acao=voltar-no-lugar]").Click());
        Esperar(t, () => t.FindAll("[data-demonstrativo]").Count == 0);
        t.FindAll("[data-flutuante=repasse-do-profissional]").Should().ContainSingle("Voltar volta ao detalhe do profissional");
    }

    [Fact]
    public void Quem_so_ve_nao_recebe_o_botao_de_fechar_nem_de_regra()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SoVe());
        var t = Abrir();

        t.FindAll("[data-profissional]").Should().HaveCount(3, "ler continua valendo");
        AbrirProfissional(t, "Dr. Rafael Moura");
        t.FindAll("#rp-vencimento, [data-acao=incluir-ajuste]").Should().BeEmpty();
        var fechar = t.Find("[data-acao=fechar-repasse]");
        fechar.HasAttribute("disabled").Should().BeTrue("quem só vê não fecha: o botão diz isso no estado, sem frase solta");
        fechar.GetAttribute("title").Should().Be("Só a gestora fecha o repasse");
        NaFila(t, () => t.Find("[data-flutuante=repasse-do-profissional] .flutua__pe button:not([data-mais-acoes])").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=repasse-do-profissional]").Count == 0);

        t.Find("#aba-regras").Click();
        Esperar(t, () => t.FindAll("[data-regra-de]").Count == 7);
        t.FindAll("[data-acao=nova-regra], [data-acao=encerrar-regra]").Should().BeEmpty();
        typeof(Tela).GetCustomAttributes(typeof(CDML.Web.Entrada.Sessao.ExigePermissaoAttribute), false).Cast<CDML.Web.Entrada.Sessao.ExigePermissaoAttribute>()
            .Should().ContainSingle().Which.Permissao.Should().Be(P.Ver);
    }

    [Fact]
    public void O_que_o_sistema_nao_sabe_fica_em_branco_e_marcado_quem_recebe_categoria_impedimento_e_avisos()
    {
        var falso = new RepassesComLacunas();
        Services.AddSingleton<IRepasses>(falso);
        var camada = RenderComponent<CamadaDeDialogos>();
        var t = Abrir();
        NaFila(t, () => t.Find("[data-profissional]").Click());
        Esperar(t, () => t.FindAll("[data-detalhe] [data-regra]").Count == 1);

        t.Find("[data-aviso=sem-regra]").TextContent.Should().Contain("2 atendimentos sem regra de repasse").And.Contain("ficam de fora até a regra ser cadastrada");
        t.Find("[data-aviso=sem-cadastro]").TextContent.Should().Contain("1 guia baixada tem executante fora do cadastro de profissionais").And.Contain("não entra em repasse");
        t.Find("[data-fora=SemRegra]").ClassList.Should().Contain("aviso--atencao");
        t.Find("#rp-quem").ClassList.Should().Contain("escolha--vazia", "nunca um palpite de quem recebe");
        t.Find("#rp-quem").TextContent.Should().Contain("Escolha quem recebe");
        t.Find("#rp-categoria option[selected]").TextContent.Should().Be("Escolha…");

        t.Find("#rp-vencimento").Change("25/11/2026");
        t.Find("[data-acao=fechar-repasse]").Click();
        camada.WaitForElement("[data-sim]").Click();
        Esperar(t, () => t.FindAll("#rp-quem-erro").Count == 1);
        t.Find("#rp-quem-erro").TextContent.Should().Be("Escolha quem recebe.");

        t.Find("#rp-quem").Click();
        t.Find($"[data-escolha-popout=rp-quem] [data-opcao='{RepassesComLacunas.QuemRecebe}']").Click();
        t.Find("#rp-categoria").Change(RepassesComLacunas.Categoria.ToString());
        t.Find("[data-acao=fechar-repasse]").Click();
        camada.WaitForElement("[data-sim]").Click();
        Esperar(t, () => falso.Pedidos.Count == 2);
        falso.Pedidos[^1].Should().Be(new PedidoDeFechamentoDeRepasse(RepassesComLacunas.Profissional, 2026, 10, new DateOnly(2026, 11, 25), RepassesComLacunas.QuemRecebe, RepassesComLacunas.Categoria));
        Esperar(t, () => t.FindAll("[data-recusa]").Count == 1);
        t.Find("[data-recusa]").TextContent.Should().Contain("Outubro de 2026 está fechado", "a recusa sem campo aparece junto da ação, em frase");

        NaFila(t, () => t.Find("[data-flutuante=repasse-do-profissional] .flutua__pe button:not([data-mais-acoes])").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=repasse-do-profissional]").Count == 0);
        t.Find("#repasses-mes").Change("2026-11");
        Esperar(t, () => t.FindAll("[data-profissional]").Count > 0);
        NaFila(t, () => t.Find("[data-profissional]").Click());
        Esperar(t, () => t.FindAll("[data-impedimento]").Count == 1);
        Texto(t.Find("[data-impedimento]")).Should().Be("Novembro de 2026 ainda não terminou: o repasse fecha a partir de 01/12/2026.");
        t.FindAll("[data-acao=fechar-repasse]").Should().BeEmpty("a tela não oferece o que o serviço recusaria");
    }

    [Fact]
    public void Ajuste_com_motivo_entra_no_repasse_e_se_cancela_com_motivo()
    {
        var t = Abrir();
        AbrirProfissional(t, "Dr. Rafael Moura");
        NaFila(t, () => t.Find("[data-acao=incluir-ajuste]").Click());
        Esperar(t, () => t.FindAll("#aj-valor").Count == 1);
        NaFila(t, () => t.Find("[data-acao=salvar-ajuste]").Click());
        Esperar(t, () => t.FindAll("#aj-motivo-erro").Count == 1);
        t.Find("#aj-valor-erro").TextContent.Should().Be("Informe o valor do ajuste (negativo para abater).");

        NaFila(t, () => t.Find("#aj-valor").Change("50,00"));
        NaFila(t, () => t.Find("#aj-motivo").Input("Plantão de sábado combinado"));
        NaFila(t, () => t.Find("[data-acao=salvar-ajuste]").Click());
        Esperar(t, () => t.FindAll("[data-ajuste]").Count == 1);
        Texto(t.Find("[data-detalhe] [data-total]")).Should().Be("R$6.961,68", "o ajuste soma ao repasse");
        Linha(t, "Dr. Rafael Moura").Should().Contain("R$6.961,68");

        NaFila(t, () => t.Find("[data-acao=cancelar-ajuste]").Click());
        Esperar(t, () => t.FindAll("#caj-motivo").Count == 1);
        NaFila(t, () => t.Find("#caj-motivo").Input("Plantão não aconteceu"));
        NaFila(t, () => t.Find("[data-acao=confirmar-cancelar-ajuste]").Click());
        Esperar(t, () => t.FindAll("[data-ajuste]").Count == 0);
        Texto(t.Find("[data-detalhe] [data-total]")).Should().Be("R$6.911,68");
    }

    [Fact]
    public void Regra_so_do_particular_pede_o_atendimento_e_o_calculo_e_nao_pede_faturado_ou_recebido()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("#aba-regras").Click());
        Esperar(t, () => t.FindAll("[data-acao=nova-regra]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=nova-regra]").Click());
        Esperar(t, () => t.FindAll("#rg-origem").Count == 1);
        t.Find("[data-flutuante=regra]").ClassList.Should().Contain("modal--detalhe", "formulário com mais de 2 campos vai em pop-out grande");
        t.FindAll("#rg-base").Should().ContainSingle();
        t.FindAll("[data-campos-do-particular]").Should().BeEmpty();

        NaFila(t, () => t.Find("#rg-origem-Particular").Click());
        Esperar(t, () => t.FindAll("[data-campos-do-particular]").Count == 1);
        t.FindAll("#rg-atendimento, #rg-calculo").Should().HaveCount(2);
        t.FindAll("#rg-base").Should().BeEmpty("no particular, o repasse é sempre sobre o dinheiro que entrou");
        t.Find("#rg-calculo [aria-checked=true]").TextContent.Should().Be("O que entrou, depois do desconto");
    }

    private sealed class SoVe : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Camila Financeiro";
        public bool Pode(string permissao) => permissao == P.Ver;
    }

    /// <summary>Falha na leitura enquanto <see cref="Falhar"/>; depois devolve uma competência vazia.</summary>
    private sealed class RepassesQueFalham : IRepasses
    {
        public Task<ResultadoDaAcao> IncluirAjusteAsync(NovoAjusteDeRepasse ajuste, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<ResultadoDaAcao> CancelarAjusteAsync(Guid ajusteId, string? motivo, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));

        public bool Falhar { get; set; } = true;

        public Task<ResumoDosRepasses> ResumirAsync(int ano, int mes, CancellationToken ct = default) => Falhar
            ? Task.FromException<ResumoDosRepasses>(new InvalidOperationException("banco fora do ar (teste)"))
            : Task.FromResult(new ResumoDosRepasses(ano, mes, 0, 0, 0, 0, null, 0, 0, 0, 0, []));

        public Task<PreviaDoRepasse?> DetalharAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default) => Task.FromResult<PreviaDoRepasse?>(null);
        public Task<ResultadoDaAcao> FecharAsync(PedidoDeFechamentoDeRepasse pedido, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<ResultadoDaAcao> EstornarAsync(Guid fechamentoId, string? motivo, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<IReadOnlyList<RegraDeRepasseNaLista>> RegrasAsync(bool incluirEncerradas, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<RegraDeRepasseNaLista>>([]);
        public Task<OpcoesDeRegraDeRepasse> OpcoesDeRegraAsync(CancellationToken ct = default) => Task.FromResult(new OpcoesDeRegraDeRepasse([], [], []));
        public Task<ResultadoDaAcao> IncluirRegraAsync(RegraDeRepasseInformada regra, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<ResultadoDaAcao> EncerrarRegraAsync(Guid regraId, DateOnly? ultimoDia, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
    }

    /// <summary>Um profissional sem cadastro para pagamento, num plano de contas sem a categoria de repasses; guarda os pedidos que a tela manda.</summary>
    private sealed class RepassesComLacunas : IRepasses
    {
        public Task<ResultadoDaAcao> IncluirAjusteAsync(NovoAjusteDeRepasse ajuste, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<ResultadoDaAcao> CancelarAjusteAsync(Guid ajusteId, string? motivo, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));

        public static readonly Guid Profissional = Guid.NewGuid();
        public static readonly Guid QuemRecebe = Guid.NewGuid();
        public static readonly Guid Categoria = Guid.NewGuid();

        public List<PedidoDeFechamentoDeRepasse> Pedidos { get; } = [];

        public Task<ResumoDosRepasses> ResumirAsync(int ano, int mes, CancellationToken ct = default) => Task.FromResult(
            new ResumoDosRepasses(ano, mes, 90m, 90m, 1, 0, null, 0, 0, 2, 1, [new ProfissionalNoRepasse(Profissional, "Dra. Exemplo Repasse", null, 90m, SituacaoDoRepasse.AFechar, 2)]));

        public Task<PreviaDoRepasse?> DetalharAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default) => Task.FromResult<PreviaDoRepasse?>(
            new PreviaDoRepasse(Profissional, "Dra. Exemplo Repasse", null, ano, mes, SituacaoDoRepasse.AFechar, "Regra vigente desde 01/01/2026: 60% do faturado.",
                [new OrigemDoRepasse("Consulta em consultório", "Convênio Alfa Saúde · 1 guia", BaseDoRepasse.Faturado, 150m, "60%", 90m, 1)],
                [new ForaDoRepasse(MotivoDeFicarDeFora.SemRegra, 2, 160m, "2 guias (R$ 160,00) sem regra de repasse para Exame fictício. Cadastre a regra em Regras de repasse para elas entrarem.")],
                90m, mes == 11 ? "Novembro de 2026 ainda não terminou: o repasse fecha a partir de 01/12/2026." : null,
                [new OpcaoDeLista(QuemRecebe, "Dra. Exemplo Repasse")], [new OpcaoDeLista(Categoria, "5.01 Repasses")], null));

        public Task<ResultadoDaAcao> FecharAsync(PedidoDeFechamentoDeRepasse pedido, CancellationToken ct = default)
        {
            Pedidos.Add(pedido);
            return Task.FromResult(pedido.ContraparteId is null
                ? ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["Contraparte"] = "Escolha quem recebe." })
                : ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["Mes"] = "Outubro de 2026 está fechado: não dá para lançar com data de 01/10/2026." }));
        }

        public Task<ResultadoDaAcao> EstornarAsync(Guid fechamentoId, string? motivo, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<IReadOnlyList<RegraDeRepasseNaLista>> RegrasAsync(bool incluirEncerradas, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<RegraDeRepasseNaLista>>([]);
        public Task<OpcoesDeRegraDeRepasse> OpcoesDeRegraAsync(CancellationToken ct = default) => Task.FromResult(new OpcoesDeRegraDeRepasse([], [], []));
        public Task<ResultadoDaAcao> IncluirRegraAsync(RegraDeRepasseInformada regra, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<ResultadoDaAcao> EncerrarRegraAsync(Guid regraId, DateOnly? ultimoDia, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
    }

    /// <summary>Um repasse fechado cuja conta já tem pagamento: o estorno volta recusado no campo Titulo; guarda o que a tela mandou.</summary>
    private sealed class RepassesComContaPaga : IRepasses
    {
        public Task<ResultadoDaAcao> IncluirAjusteAsync(NovoAjusteDeRepasse ajuste, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<ResultadoDaAcao> CancelarAjusteAsync(Guid ajusteId, string? motivo, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));

        public static readonly Guid Profissional = Guid.NewGuid();
        public static readonly Guid Fechamento = Guid.NewGuid();

        public List<(Guid, string?)> Estornos { get; } = [];

        public Task<ResumoDosRepasses> ResumirAsync(int ano, int mes, CancellationToken ct = default) => Task.FromResult(
            new ResumoDosRepasses(ano, mes, 154m, 0, 0, 100m, new DateOnly(2026, 11, 30), 0, 0, 0, 0, [new ProfissionalNoRepasse(Profissional, "Dra. Exemplo Repasse", null, 154m, SituacaoDoRepasse.Fechado, 0)]));

        public Task<PreviaDoRepasse?> DetalharAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default) => Task.FromResult<PreviaDoRepasse?>(
            new PreviaDoRepasse(Profissional, "Dra. Exemplo Repasse", null, ano, mes, SituacaoDoRepasse.Fechado, "Regra vigente desde 01/01/2026: 60% do faturado.",
                [new OrigemDoRepasse("Consulta em consultório", "Convênio Alfa Saúde · 1 guia", BaseDoRepasse.Faturado, 150m, "60%", 90m, 1)], [], 154m, null, [], [],
                new RepasseFechado(Fechamento, new DateTimeOffset(2026, 11, 10, 9, 0, 0, TimeSpan.FromHours(-3)), "Renata Gestora", Guid.NewGuid(), new DateOnly(2026, 11, 30))));

        public Task<ResultadoDaAcao> EstornarAsync(Guid fechamentoId, string? motivo, CancellationToken ct = default)
        {
            Estornos.Add((fechamentoId, motivo));
            return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string>
            {
                ["Titulo"] = "A conta a pagar deste repasse já tem pagamento registrado (R$ 54,00): estorne o pagamento em Contas a pagar e depois estorne o fechamento.",
            }));
        }

        public Task<ResultadoDaAcao> FecharAsync(PedidoDeFechamentoDeRepasse pedido, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<IReadOnlyList<RegraDeRepasseNaLista>> RegrasAsync(bool incluirEncerradas, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<RegraDeRepasseNaLista>>([]);
        public Task<OpcoesDeRegraDeRepasse> OpcoesDeRegraAsync(CancellationToken ct = default) => Task.FromResult(new OpcoesDeRegraDeRepasse([], [], []));
        public Task<ResultadoDaAcao> IncluirRegraAsync(RegraDeRepasseInformada regra, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
        public Task<ResultadoDaAcao> EncerrarRegraAsync(Guid regraId, DateOnly? ultimoDia, CancellationToken ct = default) => Task.FromResult(ResultadoDaAcao.Recusado("não usado"));
    }
}
