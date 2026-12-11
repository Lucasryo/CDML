using Bunit;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Web.Telas.Analise;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Caixa simples (dono, 26/11/2026): Entradas e saídas no lugar do caixa (sem abrir, fechar, contar nem gaveta), a saída lançada
/// com quem lançou, e o relatório como folha A4 de documento (o RDO do dia e do mês sai por ela). Sobre a prévia.
/// </summary>
public class EntradasESaidasTelaTests : ContextoDasTelas
{
    private IRenderedComponent<EntradasESaidas> Abrir()
    {
        var t = RenderComponent<EntradasESaidas>();
        Esperar(t, () => t.FindAll("[data-numero]").Count == 3);
        return t;
    }

    [Fact]
    public void O_dia_tem_entrou_saiu_saldo_por_forma_e_a_lista_com_quem_lancou_sem_nada_de_caixa()
    {
        var t = Abrir();
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Entrou no balcão", "Saiu", "Saldo do dia");
        t.FindAll("[data-por-forma] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Dinheiro", "PIX", "Débito", "Crédito");
        t.FindAll("thead th").Select(h => h.TextContent).Should().Equal("Hora", "Paciente ou descrição", "Forma", "Quem lançou", "Situação", "Valor");
        t.FindAll("[data-lancado-por]").Should().OnlyContain(c => !string.IsNullOrWhiteSpace(c.TextContent));
        t.Markup.Should().NotContain("Abrir o caixa").And.NotContain("Fechar o caixa").And.NotContain("gaveta").And.NotContain("Conferir");
        t.FindAll("[data-acao=receber]").Should().ContainSingle().Which.GetAttribute("href").Should().Be("recepcao");
        t.FindAll("[data-acao=dia-seguinte]").Should().BeEmpty("amanhã não tem entradas: a seta só aparece em dia passado");
        t.Find("[data-numero=saldo]").TextContent.Should().Contain("fecha sozinho à meia-noite");
    }

    /// <summary>
    /// Produção (01/12/2026, Telegram): ir ao dia 27/11 travava Entradas e saídas com InvalidOperationException. Um recebimento
    /// devolvido no MESMO dia gera duas linhas (a entrada e a devolução) com o mesmo Id e a mesma forma; a chave da linha era
    /// "Id:Forma", o @key repetido derruba o Blazor ("More than one sibling ... has the same key value").
    /// </summary>
    [Fact]
    public async Task Recebimento_devolvido_no_mesmo_dia_aparece_duas_vezes_sem_derrubar_a_tela()
    {
        var balcao = Services.GetRequiredService<CDML.Web.Contratos.IBalcaoNaTela>();
        var recebido = (await balcao.TurnoAsync()).Recebimentos[0];
        (await balcao.EstornarAsync(recebido.RecebimentoId, "Cobrado em dobro (teste)")).Ok.Should().BeTrue();

        var t = RenderComponent<EntradasESaidas>();
        Esperar(t, () => t.FindAll("[data-numero]").Count == 3);
        var linhas = t.FindAll("tr[data-chave]").Select(tr => tr.GetAttribute("data-chave")).ToList();
        linhas.Should().OnlyHaveUniqueItems("cada linha tem a sua chave: a entrada e a devolução do mesmo recebimento são duas");
        t.FindAll("tr[data-chave]").Count(tr => tr.GetAttribute("data-chave")!.Contains(recebido.RecebimentoId.ToString(), StringComparison.Ordinal))
            .Should().Be(2, "a entrada riscada e a devolução");
    }

    /// <summary>
    /// v106 (dono, 02/12/2026): devolver PARTE do comprovante no detalhe da entrada, na forma escolhida, com motivo. Sem motivo, a
    /// frase fica junto do campo e nada sai; com motivo, a devolução entra na lista (na forma em que saiu) e o comprovante vale o resto.
    /// </summary>
    [Fact]
    public async Task Devolver_parte_pede_motivo_entra_na_lista_e_o_comprovante_vale_o_resto()
    {
        var recebimento = (await Services.GetRequiredService<CDML.Web.Contratos.IBalcaoNaTela>().TurnoAsync()).Recebimentos[0].RecebimentoId;
        var t = Abrir();
        var chave = t.FindAll("tr[data-lancamento=entrada]").Select(l => l.GetAttribute("data-chave")!).First(c => c.Contains(recebimento.ToString(), StringComparison.Ordinal));
        var devolucoesAntes = t.FindAll("tr[data-lancamento=estorno]").Count;
        NaFila(t, () => t.Find($"tr[data-chave='{chave}']").Click());
        Esperar(t, () => t.FindAll("[data-acao=estornar]").Count == 1);
        t.FindAll("[data-acao=devolver-parte]").Should().ContainSingle(t.Find("[data-acao=estornar]").TextContent);
        NaFila(t, () => t.Find("[data-acao=devolver-parte]").Click());
        Esperar(t, () => t.FindAll("#dp-valor").Count == 1);
        t.Find("[data-flutuante=devolver-parte] [data-resumo-acao]").TextContent.Should().Contain("Fica valendo");
        (t.Find("#dp-valor").GetAttribute("value") ?? string.Empty).Should().BeEmpty("v118 (LQ9): o valor se digita; cheio já escrito vira devolução inteira sem querer");
        NaFila(t, () => t.Find("[data-acao=confirmar-devolver-parte]").Click());
        Esperar(t, () => t.FindAll("#dp-valor-erro").Count == 1);

        NaFila(t, () => t.Find("#dp-valor").Change("10,00"));
        NaFila(t, () => t.Find("[data-acao=confirmar-devolver-parte]").Click());
        Esperar(t, () => t.FindAll("#dp-motivo-erro").Count == 1);
        t.FindAll("[data-flutuante=devolver-parte]").Should().ContainSingle("recusada, nada foi devolvido e o pop-out fica");

        NaFila(t, () => t.Find("#dp-motivo").Input("Valor lançado a mais (teste)"));
        NaFila(t, () => t.Find("[data-acao=confirmar-devolver-parte]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=devolver-parte]").Count == 0);
        Esperar(t, () => t.FindAll("tr[data-lancamento=estorno]").Count == devolucoesAntes + 1);
        t.FindAll("tr[data-lancamento=estorno]").Should().Contain(l => l.TextContent.Contains("Valor lançado a mais (teste)", StringComparison.Ordinal));

        var comprovante = (await Services.GetRequiredService<CDML.Web.Contratos.IBalcaoNaTela>().ComprovanteAsync(recebimento))!;
        (comprovante.Estornado, comprovante.Devolvido, comprovante.Liquido).Should().Be((false, 10m, comprovante.Total - 10m));
        var tela = RenderComponent<TelaDoComprovante>(p => p.Add(x => x.Id, recebimento));
        Esperar(tela, () => tela.FindAll("[data-vale]").Count == 1);
        tela.FindAll("[data-devolucao]").Should().ContainSingle();
        tela.Markup.Should().NotContain("Valor lançado a mais", "o comprovante circula: o motivo fica na trilha, não na folha");
    }

    [Fact]
    public void Lancar_saida_recusa_sem_motivo_junto_do_campo_e_lancada_entra_na_lista_com_quem_lancou()
    {
        var t = Abrir();
        var antes = t.FindAll("tr[data-lancamento=saida]").Count;
        NaFila(t, () => t.Find("[data-acao=lancar-saida]").Click());
        Esperar(t, () => t.FindAll("#ls-valor").Count == 1 && t.FindAll("#ls-categoria").Count == 1);
        t.Find("#ls-categoria option:checked, #ls-categoria").Should().NotBeNull("a categoria padrão vem escolhida");

        NaFila(t, () => t.Find("#ls-valor").Change("12,50"));
        NaFila(t, () => t.Find("[data-acao=confirmar-saida]").Click());
        Esperar(t, () => t.FindAll("#ls-motivo-erro").Count == 1);
        t.FindAll("[data-flutuante=lancar-saida]").Should().ContainSingle("recusada, nada foi lançado e o pop-out fica");

        NaFila(t, () => t.Find("#ls-motivo").Input("Compra de copos descartáveis"));
        t.Find("[data-flutuante=lancar-saida] [data-resumo-acao]").TextContent.Should().Contain("12,50");
        NaFila(t, () => t.Find("[data-acao=confirmar-saida]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=lancar-saida]").Count == 0);
        Esperar(t, () => t.FindAll("tr[data-lancamento=saida]").Count == antes + 1);
        var linha = t.FindAll("tr[data-lancamento=saida]").First(l => l.TextContent.Contains("Compra de copos descartáveis", StringComparison.Ordinal));
        linha.QuerySelector("[data-lancado-por]")!.TextContent.Should().NotBeNullOrWhiteSpace();
        linha.QuerySelector("[data-valor-do-lancamento]")!.TextContent.Should().Contain("12,50");
    }

    [Fact]
    public void O_endereco_antigo_do_caixa_leva_a_entradas_e_saidas()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        RenderComponent<CDML.Web.Telas.Financeiro.TelaDoCaixa>();
        nav.ToBaseRelativePath(nav.Uri).Should().Be("recepcao/caixa");
    }

    [Fact]
    public void A_folha_do_relatorio_e_um_documento_A4_com_timbre_resumo_tabelas_e_sem_dado_no_lugar_do_zero()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("relatorios/imprimir?tipo=Atendimentos&de=2026-11-01&ate=2026-11-30");
        var f = RenderComponent<RelatorioImpresso>();
        Esperar(f, () => f.FindAll("[data-relatorio-a4]").Count == 1);
        f.Find("article.declaracao").Should().NotBeNull("a folha de todo documento: margens reais, pé da clínica e Página X de Y");
        f.FindAll("[data-timbre]").Should().ContainSingle();
        f.Find("[data-periodo]").TextContent.Should().Be("Novembro de 2026");
        f.FindAll("[data-resumo] [data-numero]").Should().NotBeEmpty();
        f.FindAll("[data-tabela-da-folha]").Should().NotBeEmpty();
        f.FindAll("[data-acao=imprimir]").Should().ContainSingle();
        f.Markup.Should().NotContain("01/11/2026 a 30/11/2026", "o período vai por extenso no cabeçalho, uma vez");
    }

    [Theory]
    [InlineData("2026-11-26", "2026-11-26", "Dia 26/11/2026 (quinta-feira)")]
    [InlineData("2026-11-01", "2026-11-30", "Novembro de 2026")]
    [InlineData("2026-11-03", "2026-11-17", "03/11/2026 a 17/11/2026")]
    public void O_periodo_da_folha_e_dia_mes_ou_intervalo(string de, string ate, string esperado) =>
        RelatorioImpresso.PeriodoDaFolha(DateOnly.Parse(de, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(ate, System.Globalization.CultureInfo.InvariantCulture))
            .Should().Be(esperado);
}

/// <summary>A tabela larga do RDO (Dia e Acumulado lado a lado) vira duas, para o nome não quebrar na folha nem a tabela rolar em 1024.</summary>
public class PartesDaTabelaTests
{
    [Fact]
    public void Dia_e_acumulado_lado_a_lado_viram_duas_tabelas_com_o_nome_em_cada()
    {
        var t = new TabelaDoRelatorio("Produção por profissional",
            [new("Profissional"), new("Dia: atendimentos", TipoDaColuna.Inteiro), new("Dia: produzido", TipoDaColuna.Dinheiro),
             new("Acumulado: atendimentos", TipoDaColuna.Inteiro), new("Acumulado: produzido", TipoDaColuna.Dinheiro)],
            [["Dra. Lívia Moraes", 2, 0m, 6, 700m]], ["Total", 2, 0m, 6, 700m]);
        var partes = PartesDaTabela.Dividir(t);
        partes.Select(p => p.Titulo).Should().Equal("Produção por profissional · Dia", "Produção por profissional · Acumulado");
        partes[0].Colunas.Select(c => c.Rotulo).Should().Equal("Profissional", "Atendimentos", "Produzido");
        partes[1].Linhas[0].Should().Equal("Dra. Lívia Moraes", 6, 700m);
        partes[1].Total.Should().Equal("Total", 6, 700m);
    }

    [Fact]
    public void Tabela_de_outro_formato_passa_inteira()
    {
        var t = new TabelaDoRelatorio("Recebimentos por forma", [new("Forma"), new("Dia", TipoDaColuna.Dinheiro), new("Acumulado", TipoDaColuna.Dinheiro)], []);
        PartesDaTabela.Dividir(t).Should().ContainSingle().Which.Should().BeSameAs(t);
    }
}
