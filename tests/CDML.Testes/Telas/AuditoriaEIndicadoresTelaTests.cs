using System.Reflection;
using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Design;
using CDML.Web.Entrada.Sessao;
using CDML.Web.Telas.Analise;
using CDML.Web.Telas.Faturamento;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Fat = CDML.Aplicacao.Faturamento.PermissoesDoFaturamento;
using Fin = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;

namespace CDML.Testes.Telas;

/// <summary>Quem só vê o financeiro: nos Indicadores, fica sem os blocos do faturamento.</summary>
internal sealed class SoVeOFinanceiro : IUsuarioAtual
{
    public Guid? Id { get; } = Guid.NewGuid();
    public string Nome => "Pessoa Fictícia Só Financeiro";
    public bool Pode(string permissao) => permissao == Fin.Ver;
}

/// <summary>
/// A tela Auditoria sobre a prévia (hoje: 12/11/2026): 11 guias em rascunho e prontas; a 158 tem a carteirinha vencida, a 159
/// está sem senha e sem data de autorização e a 160 tem um procedimento sem preço.
/// </summary>
public class AuditoriaTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Auditoria> Abrir()
    {
        var t = RenderComponent<Auditoria>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        return t;
    }

    [Fact]
    public void Abre_com_os_numeros_as_duas_abas_e_as_regras_que_seguram_guias()
    {
        var t = Abrir();
        t.Find("h1").TextContent.Should().Be("Auditoria e lotes");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle();
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Guias conferidas", "Sem pendência", "Com pendência", "Com aviso");
        t.FindAll("[data-numero] [data-conta]").Select(n => n.TextContent).Should().Equal("11", "8", "3", "0");
        t.Find("[data-numero=conferidas]").TextContent.Should().Contain("de 4 convênios");
        t.Find("[data-ja-prontas]").TextContent.Should().Be("5 já marcadas como prontas");
        t.Find("[data-numero=com-pendencia]").TextContent.Should().Contain(Formato.Dinheiro(234.57m));
        t.FindAll(".segmentado--abas [role=tab]").Select(a => a.TextContent.Replace("\u00A0", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal)).Should().Equal("Oqueaauditoriaencontrou4", "Lotes2");

        var linhas = t.FindAll("tr[data-linha]");
        linhas.Select(l => l.QuerySelector("[data-regra]")!.TextContent).Should().Equal(
            "Autorização exigida sem senha", "Autorização sem data", "Carteirinha vencida antes do atendimento", "Procedimento sem preço na tabela do convênio");
        linhas.Select(l => l.GetAttribute("data-efeito")).Should().OnlyContain(e => e == "bloqueia");
        linhas.Select(l => l.QuerySelector(".selo")!.TextContent).Should().OnlyContain(s => s == "Bloqueia");
        linhas.Select(l => l.QuerySelector("[data-guias]")!.TextContent).Should().OnlyContain(n => n == "1");
        linhas[3].TextContent.Should().Contain("Operadora Exemplo");
        t.FindAll(".botao--principal").Should().BeEmpty("sem regra escolhida não há ação principal");
        t.Markup.Should().NotContain("Gerar lote", "a geração é da aba Lotes").And.NotContain("versão").And.NotContain("glosa evitada");
    }

    [Fact]
    public void Regra_escolhida_mostra_as_guias_que_ela_segura_e_a_porta_para_as_guias()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("tr[data-regra-codigo='carteirinha-vencida']").Click());
        t.Find("[data-detalhe-grande] .flutua__cab h2").TextContent.Should().Be("Carteirinha vencida antes do atendimento");
        var guia = t.FindAll("[data-guias-da-regra] a").Should().ContainSingle().Subject;
        guia.GetAttribute("data-guia-numero").Should().Be("158");
        guia.GetAttribute("href").Should().StartWith("faturamento/guias?guia=");
        guia.TextContent.Should().Contain("José Roberto Alves").And.Contain("Nº 158").And.Contain("A carteirinha venceu em 30/10/2026").And.Contain("120,00");
        var convenio = Services.GetRequiredService<CDML.Web.Previa.BancoDasGuiasDaPrevia>().Convenios.Single(c => c.Nome == "Convênio Fictício A").Convenio.Id;
        t.FindAll(".botao--principal").Should().ContainSingle().Which.Should().Match<AngleSharp.Dom.IElement>(b =>
            b.TextContent == "Abrir nas guias" && b.GetAttribute("href") == $"faturamento/guias?pendencia=1&convenio={convenio}");
        t.Find("[data-efeito-em-frase]").TextContent.Should().Contain("não fica pronta");
    }
}

/// <summary>
/// A tela Indicadores sobre a prévia (hoje: 12/11/2026). Em novembro há dois retornos registrados: a guia 145 (Convênio
/// Fictício A, 34 dias, glosa de R$ 54,35 em R$ 217,40) e a 148 (Convênio Fictício C, 27 dias, glosa de R$ 66,40 em R$ 132,80).
/// </summary>
public class IndicadoresTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Indicadores> Abrir()
    {
        var t = RenderComponent<Indicadores>();
        Esperar(t, () => t.FindAll("[data-numero] .indicador__rotulo").Count > 0 && t.FindAll("[data-estado=carregando]").Count == 0);
        return t;
    }

    /// <summary>Os rótulos da faixa do topo (fora da aba Atendimentos, que tem a faixa dela).</summary>
    private static string[] RotulosDoTopo(IRenderedFragment t) => t.FindAll(".indicador__rotulo").Where(r => r.Closest("[data-atendimentos-do-particular]") is null).Select(r => r.TextContent).ToArray();

    private static void AbaConvenios(IRenderedComponent<Indicadores> t) => NaFila(t, () => t.Find("#aba-convenios").Click());

    private static string[] Abas(IRenderedFragment t) => t.FindAll(".segmentado--abas [role=tab]").Select(a => a.TextContent.Replace("\u00A0", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal)).ToArray();

    [Fact]
    public void Abre_no_mes_com_a_meta_no_lugar_de_entrou_e_as_tabelas_de_prazo_e_glosa_por_convenio()
    {
        var t = Abrir();
        t.Find("h1").TextContent.Should().Be("Indicadores");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle();
        t.Find("[data-periodo]").TextContent.Should().Be("De 01/11/2026 até hoje, 12/11/2026.");
        t.FindAll(".segmentado:not(.segmentado--abas) [role=tab]").Select(a => a.TextContent).Should().Equal("Semana", "Mês", "Trimestre", "Ano");
        RotulosDoTopo(t).Should().Equal("Receita sobre a meta", "Prazo real de pagamento", "Glosa", "Particular em atraso");
        t.Find("[data-numero=prazo]").TextContent.Should().Contain("31").And.Contain("do registro da guia ao retorno registrado, em 2 guias");
        t.Find("[data-numero=glosa] [data-conta]").TextContent.Should().Be("34,5%");
        t.Find("[data-numero=glosa]").TextContent.Should().Contain($"{Formato.Dinheiro(120.75m)} de {Formato.Dinheiro(350.20m)}");
        t.Find("[data-glosa-anterior]").TextContent.Should().Be("era 54,4% em outubro");
        t.Find("[data-numero=particular]").TextContent.Should().MatchRegex(@"\d+ pacientes? na régua de cobrança, hoje");
        Abas(t).Take(3).Should().Equal("Atendimentos", "Convênios2", "Receitaemeta");
        Esperar(t, () => t.FindAll("[data-atendimentos-do-particular]").Count == 1);   // o particular primeiro
        AbaConvenios(t);

        var prazos = t.FindAll("[data-prazo-do-convenio]");
        prazos.Select(l => l.QuerySelector("a")!.TextContent).Should().Equal("Convênio Fictício A", "Convênio Fictício C");
        prazos.Select(l => l.QuerySelector("[data-prazo-real]")!.TextContent).Should().Equal("34 dias", "27 dias");
        prazos[0].TextContent.Should().Contain("30 dias").And.Contain("4 dias além do combinado");
        prazos[1].TextContent.Should().Contain("3 dias antes do combinado");
        t.Find("[data-prazo-por-convenio]").TextContent.Should().Contain("ao retorno registrado em Guias").And.NotContain("crédito no banco");
        t.FindAll("[data-glosa-do-convenio]").Select(l => l.QuerySelector("[data-glosa-percentual]")!.TextContent).Should().Equal("50,0%", "25,0%");
        t.Find("[data-glosa-total]").TextContent.Should().Contain("34,5%");
        t.FindAll(".botao--principal").Should().BeEmpty("a tela é de leitura");
        t.Markup.Should().NotContain("Exportar").And.NotContain("Atualizar os prazos").And.NotContain("Profissionais");
    }

    [Fact]
    public void Trocar_o_periodo_rele_e_a_aba_particular_mostra_as_faixas_da_regua()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("#aba-Trimestre").Click());
        Esperar(t, () => t.Find("[data-periodo]").TextContent.StartsWith("De 01/10/2026", StringComparison.Ordinal));
        t.FindAll("[data-numero] .indicador__rotulo")[0].TextContent.Should().Be("Entrou no 4º trimestre");
        AbaConvenios(t);
        t.FindAll("[data-prazo-do-convenio]").Should().HaveCount(4, "no trimestre entram os retornos de outubro");
        t.FindAll("[data-glosa-anterior]").Should().BeEmpty("sem retorno no trimestre anterior não há com o que comparar");

        NaFila(t, () => t.Find("#aba-particular").Click());
        t.FindAll("[data-faixa]").Should().NotBeEmpty();
        t.Find("[data-particular-por-faixa]").TextContent.Should().Contain("Não muda com o período");
        t.Find("[data-acao=abrir-regua]").GetAttribute("href").Should().Be("cobranca");
        var total = t.Find("[data-faixa-total]").TextContent;
        total.Should().Contain(t.Find("[data-numero=particular] .valor, [data-numero=particular] .indicador__valor").TextContent.Trim(), "o total das faixas é o número do topo");
    }

    [Fact]
    public void Quem_so_ve_um_modulo_ve_so_os_blocos_dele()
    {
        Services.AddScoped<IUsuarioAtual, SoVeOFaturamento>();
        var t = Abrir();
        t.FindAll("[data-numero]").Select(n => n.GetAttribute("data-numero")).Should().Equal("prazo", "glosa");
        Abas(t).Should().Equal("Convênios2");
        t.FindAll("[data-prazo-do-convenio]").Should().HaveCount(2);
    }

    [Fact]
    public void Quem_so_ve_o_financeiro_fica_com_o_que_entrou_e_o_particular_e_a_pagina_aceita_qualquer_das_duas_permissoes()
    {
        Services.AddScoped<IUsuarioAtual, SoVeOFinanceiro>();
        var t = Abrir();
        RotulosDoTopo(t).Should().Equal("Receita sobre a meta", "Particular em atraso");
        Abas(t).Should().HaveCount(3).And.Contain("Receitaemeta").And.NotContain("Convênios2");
        Esperar(t, () => t.FindAll("[data-atendimentos-do-particular]").Count == 1);
        NaFila(t, () => t.Find("#aba-meta").Click());
        t.FindAll("[data-receita-e-meta]").Should().ContainSingle();
        t.FindAll("[data-acao^=definir-meta]").Should().BeEmpty("só quem tem a permissão da gerência define a meta");
        NaFila(t, () => t.Find("#aba-particular").Click());
        t.FindAll("[data-particular-por-faixa]").Should().ContainSingle();
        t.FindAll("[data-prazo-do-convenio], [data-glosa-do-convenio]").Should().BeEmpty();

        typeof(Indicadores).GetCustomAttribute<ExigePermissaoAttribute>()!.Permissao.Split(ExigePermissaoAttribute.Ou).Should().Equal(Fin.Ver, Fat.Ver);
        typeof(Auditoria).GetCustomAttribute<ExigePermissaoAttribute>()!.Permissao.Should().Be(Fat.Ver);
    }

    [Fact]
    public void Sem_guia_com_retorno_o_bloco_explica_em_vez_de_mostrar_zero()
    {
        var banco = Services.GetRequiredService<CDML.Web.Previa.BancoDasGuiasDaPrevia>();
        lock (banco.Trava) banco.Guias.RemoveAll(g => g.RetornoEm is not null);
        var t = Abrir();
        AbaConvenios(t);
        t.FindAll("[data-numero=prazo] [data-sem-dado], [data-numero=glosa] [data-sem-dado]").Select(s => s.TextContent).Should().Equal("Sem dado", "Sem dado");
        t.Find("[data-numero=glosa]").TextContent.Should().Contain("nenhuma guia com retorno no período").And.NotContain("0,0%");
        t.Find("[data-estado=vazio]").TextContent.Should().Contain("Nenhuma guia com retorno no período").And.Contain("escolha um período maior");
    }

    [Fact]
    public void A_aba_atendimentos_abre_primeiro_com_ticket_medio_faltas_por_profissional_e_por_dia_e_segue_o_periodo()
    {
        var t = Abrir();
        Esperar(t, () => t.FindAll("[data-atendimentos-do-particular]").Count == 1);
        var bloco = t.Find("[data-atendimentos-do-particular]");
        bloco.QuerySelectorAll(".indicador__rotulo").Select(r => r.TextContent).Should().Equal("Ticket médio", "Atendidos particulares", "Faltas no particular");
        t.Find("[data-particular-numero=ticket]").TextContent.Should().Contain("265,00").And.MatchRegex(@"em \d+ recebimentos");
        t.Find("[data-particular-numero=atendidos]").TextContent.Should().Contain("por dia de atendimento");
        t.Find("[data-particular-numero=faltas] [data-conta]").TextContent.Should().MatchRegex(@"^\d+,\d%$");
        t.FindAll("[data-profissional]").Should().HaveCount(3);
        t.FindAll("[data-profissional] td:first-child").Select(c => c.TextContent).Should().Equal("Dra. Ana Exemplo", "Dr. Bruno Exemplo", "Dra. Carla Exemplo");
        t.FindAll("[data-atendimentos-por-dia]").Should().ContainSingle("no mês o gráfico por dia aparece");
        t.FindAll("[data-profissional] td:nth-child(2)").Sum(c => int.Parse(c.TextContent, Formato.PtBr)).ToString("N0", Formato.PtBr)
            .Should().Be(t.Find("[data-particular-numero=atendidos] [data-conta]").TextContent, "a soma por profissional bate com o total");

        NaFila(t, () => t.Find("#aba-Ano").Click());
        Esperar(t, () => t.Find("[data-periodo]").TextContent.StartsWith("De 01/01/2026", StringComparison.Ordinal) && t.FindAll("[data-atendimentos-do-particular]").Count == 1);
        Esperar(t, () => t.FindAll("[data-atendimentos-por-dia]").Count == 0);
        t.FindAll("[data-profissional]").Should().HaveCount(3, "no ano fica a tabela por profissional, sem barras finas demais");
    }
}
