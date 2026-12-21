using Bunit;
using CDML.Aplicacao.Analise.Metas;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Web.Moldura;
using CDML.Web.Telas.Analise;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v111, Gestão › Números e relatórios › Metas, sobre a prévia (o motor de verdade sobre dados fictícios; hoje é quinta,
/// 12/11/2026). As regras são do motor (RegrasDasMetasDaClinicaTests, MetasDaClinicaNoBancoTests); aqui, o que a tela promete:
/// as quatro linhas com o número do RDO, a recomendação com a ação, o pop-out de definir (o erro junto do campo, o salvar que
/// relê) e quem não define não vê o botão.
/// </summary>
public class MetasDaClinicaTelaTests : ContextoDasTelas
{
    private sealed class SoFinanceiro : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Camila Financeiro Fictícia";
        public bool Pode(string permissao) => permissao == PermissoesDoFinanceiro.Ver;
    }

    private IRenderedComponent<MetasDaClinica> Abrir()
    {
        var t = RenderComponent<MetasDaClinica>();
        Esperar(t, () => t.FindAll("tr[data-indicador]").Count == 4 && t.FindAll("[data-metas-da-clinica][data-estado=carregando]").Count == 0);
        return t;
    }

    [Fact]
    public async Task A_visao_mostra_os_quatro_indicadores_com_o_numero_do_rdo_e_fica_na_porta_dos_numeros()
    {
        var t = Abrir();

        t.FindAll("tr[data-indicador]").Select(l => l.GetAttribute("data-indicador")).Should().Equal("Ocupacao", "Faltas", "Ticket", "Receita");
        var rdo = await Services.GetRequiredService<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 12)));
        t.Find("tr[data-indicador=Ocupacao] [data-agora]").TextContent.Should().Be(FormatoDoRelatorio.Celula(NumerosDoRdo.Numero(rdo, "Ocupação"), TipoDaColuna.Percentual));
        t.Find("tr[data-indicador=Ticket] [data-agora]").TextContent.Should().Be(FormatoDoRelatorio.Celula(NumerosDoRdo.Numero(rdo, "Ticket médio"), TipoDaColuna.Dinheiro));
        t.Find("tr[data-indicador=Receita] [data-agora]").TextContent.Should().Be(FormatoDoRelatorio.Celula(NumerosDoRdo.Numero(rdo, "Recebido"), TipoDaColuna.Dinheiro));
        t.Find("[data-periodo-das-metas]").TextContent.Should().Contain("12/11/2026").And.Contain("A clínica");
        t.Find("[data-origem-das-metas]").TextContent.Should().Contain("Números do RDO");

        // Sem meta: a recomendação pede a meta, e nenhuma linha inventa situação.
        t.Find("[data-recomendacao]").GetAttribute("data-recomendacao").Should().Be("sem-meta");
        t.FindAll("[data-recomendacao] [data-acao=recomendacao]").Should().BeEmpty("v123 (R3-6): Definir metas é o botão do cabeçalho, uma porta só");
        t.FindAll("[data-recomendacao] [data-aviso-acoes]").Should().BeEmpty("sem ação, o aviso não leva a faixa de ações vazia (buraco embaixo da frase)");
        t.FindAll("[data-acao=definir-metas]").Should().HaveCount(1);
        t.FindAll("tr[data-indicador] [data-meta]").Should().OnlyContain(c => c.TextContent == "Sem meta");

        // A visão é uma aba da porta que já existe (nada novo no menu).
        PortasDaAnaliseEGestao.NumerosERelatorios.Visoes.Select(v => v.Endereco).Should().Contain("metas-da-clinica");
        t.FindAll("[data-porta=numeros]").Should().HaveCount(1);
        t.Markup.Should().NotContain("{0}").And.NotContain("{nome}");
    }

    [Fact]
    public void A_gerencia_define_no_popout_o_erro_fica_no_campo_e_salvar_rele_com_a_recomendacao()
    {
        var t = Abrir();
        t.FindAll("[data-flutuante=metas-da-clinica]").Should().BeEmpty("o pop-out só existe aberto");
        NaFila(t, () => t.Find("[data-acao=definir-metas]").Click());
        Esperar(t, () => t.FindAll("#meta-ocupacao").Count == 1);
        t.FindAll("#meta-receita").Should().BeEmpty("a receita da clínica é a meta de receita do mês, em Indicadores");
        t.Find("[data-receita-da-clinica]").TextContent.Should().Contain("Mudar em Indicadores");

        // Texto que não é número: o erro aparece junto do campo e nada é gravado.
        NaFila(t, () => t.Find("#meta-ocupacao").Input("muito"));
        NaFila(t, () => t.Find("[data-acao=salvar-metas]").Click());
        Esperar(t, () => t.Markup.Contains("Digite só o número, de 1 a 100.", StringComparison.Ordinal));
        t.Find("[data-recomendacao]").GetAttribute("data-recomendacao").Should().Be("sem-meta");

        // 100% de ocupação: ninguém chega; a recomendação passa a ser a da agenda, com a ação ao lado.
        NaFila(t, () => t.Find("#meta-ocupacao").Input("100"));
        NaFila(t, () => t.Find("[data-acao=salvar-metas]").Click());
        Esperar(t, () => t.FindAll("#meta-ocupacao").Count == 0 && t.Find("tr[data-indicador=Ocupacao] [data-meta]").TextContent.Contains("100,0%", StringComparison.Ordinal));
        t.Find("[data-recomendacao]").GetAttribute("data-recomendacao").Should().StartWith("ocupacao");
        t.Find("[data-recomendacao]").TextContent.Should().Contain("horário").And.Contain("Abrir a agenda");
        t.Find("[data-recomendacao] [data-acao=recomendacao]").GetAttribute("href").Should().Be("recepcao/agenda");
        Services.GetRequiredService<CDML.Web.Design.Notificacoes>().Itens.Should().Contain(n => n.Texto == "Metas salvas.");

        // Reabrir traz a meta gravada (o sistema preenche o que sabe).
        NaFila(t, () => t.Find("[data-acao=definir-metas]").Click());
        Esperar(t, () => t.FindAll("#meta-ocupacao").Count == 1);
        t.Find("#meta-ocupacao").GetAttribute("value").Should().Be("100");
    }

    [Fact]
    public async Task Por_profissional_a_receita_e_a_que_ele_produziu_e_tem_campo_proprio()
    {
        var t = Abrir();
        var painel = await Services.GetRequiredService<IMetasDaClinica>().PainelAsync();
        var prof = painel.Profissionais[0];

        NaFila(t, () => t.Find("#metas-alvo").Click());
        Esperar(t, () => t.FindAll($"[data-opcao='{prof.Id}']").Count == 1);
        NaFila(t, () => t.Find($"[data-opcao='{prof.Id}']").Click());
        Esperar(t, () => t.Find("[data-metas-da-clinica]").GetAttribute("data-alvo") == prof.Id.ToString());

        t.Find("tr[data-indicador=Receita]").TextContent.Should().Contain("Receita (produzido)");
        t.Find("[data-periodo-das-metas]").TextContent.Should().Contain(prof.Nome);
        NaFila(t, () => t.Find("[data-acao=definir-metas]").Click());
        Esperar(t, () => t.FindAll("#meta-receita").Count == 1);
        t.FindAll("[data-receita-da-clinica]").Should().BeEmpty();
    }

    [Fact]
    public void Quem_nao_define_a_meta_ve_os_numeros_sem_o_botao()
    {
        Services.AddScoped<IUsuarioAtual, SoFinanceiro>();
        var t = Abrir();
        t.FindAll("[data-acao=definir-metas]").Should().BeEmpty();
        t.FindAll("[data-recomendacao] [data-acao=recomendacao]").Should().BeEmpty("sem meta e sem poder definir, não há ação a oferecer");
    }
}
