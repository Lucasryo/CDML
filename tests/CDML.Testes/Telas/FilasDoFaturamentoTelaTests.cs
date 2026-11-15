using Bunit;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Faturamento;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Moldura;
using CDML.Web.Previa;
using CDML.Web.Telas.Faturamento;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Faturamento.PermissoesDoFaturamento;

namespace CDML.Testes.Telas;

/// <summary>Quem só vê o faturamento: não informa senha nem aprova perda.</summary>
internal sealed class SoVeOFaturamento : IUsuarioAtual
{
    public Guid? Id { get; } = Guid.NewGuid();
    public string Nome => "Pessoa Fictícia Só Leitura";
    public bool Pode(string permissao) => permissao == P.Ver;
}

/// <summary>
/// A tela Autorizações sobre a prévia (hoje: 12/11/2026). Na fila: 159 (rascunho, acupuntura sem senha), 157 (pronta,
/// senha que vence em 4 dias) e 156 (pronta, senha em dia).
/// </summary>
public class AutorizacoesTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Autorizacoes> Abrir()
    {
        var t = RenderComponent<Autorizacoes>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        return t;
    }

    private static string[] Numeros(IRenderedFragment t) => t.FindAll("[data-numero] [data-conta]").Select(n => n.TextContent).ToArray();

    private static string[] Abas(IRenderedFragment t) => t.FindAll(".segmentado--abas [role=tab]").Select(a => a.TextContent.Replace(" ", "", StringComparison.Ordinal)).ToArray();

    [Fact]
    public void Abre_com_os_numeros_as_abas_e_a_fila_da_que_mais_pede_acao_a_que_esta_em_dia()
    {
        var t = Abrir();
        t.Find("h1").TextContent.Should().Be("Autorizações");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle("toda tela tem o ? que diz para que ela serve");
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Sem senha", "Vencidas", "Vencendo", "Em dia");
        Numeros(t).Should().Equal("1", "0", "1", "1");
        Abas(t).Should().Equal("Sem senha1", "Vencidas0", "Vencendo1", "Em dia1", "Todas3");

        var linhas = t.FindAll("tr[data-linha]");
        linhas.Select(l => l.GetAttribute("data-guia-numero")).Should().Equal("159", "157", "156");
        linhas.Select(l => l.GetAttribute("data-autorizacao")).Should().Equal("sem-senha", "vencendo", "em-dia");
        linhas.Select(l => l.QuerySelector(".selo")!.TextContent).Should().Equal("Sem senha", "Vence em 4 dias", "Em dia");
        linhas[0].QuerySelector("[data-senha]")!.TextContent.Should().Be("Sem senha");
        linhas[0].TextContent.Should().Contain("Lucas Henrique Barros").And.Contain("Convênio Fictício A").And.Contain("Acupuntura por sessão");
        linhas[1].TextContent.Should().Contain("A7740215").And.Contain("válida até 16/11/2026");
        t.FindAll(".botao--principal").Should().BeEmpty("sem guia escolhida não há ação principal na tela");
        t.Find(".detalhe__vazio").TextContent.Should().Contain("Nenhuma guia escolhida");

        NaFila(t, () => t.Find("#aba-vencendo").Click());
        t.FindAll("tr[data-linha]").Select(l => l.GetAttribute("data-guia-numero")).Should().Equal("157");
        NaFila(t, () => t.Find("#aba-vencidas").Click());
        t.Find("[data-estado=vazio]").TextContent.Should().Contain("Nenhuma guia nesta situação");
    }

    [Fact]
    public void Informar_senha_recusa_junto_do_campo_grava_inteiro_e_a_guia_fica_em_dia()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("tr[data-guia-numero='159']").Click());
        t.Find("[data-detalhe] h2").TextContent.Should().Be("Lucas Henrique Barros");
        t.Find("[data-detalhe] [data-pendencia]").TextContent.Should().Contain("O convênio exige autorização para 31601014");
        t.FindAll(".botao--principal").Should().ContainSingle().Which.TextContent.Should().Be("Informar senha");
        t.Find("#au-senha").GetAttribute("value").Should().BeNullOrEmpty("o que o sistema não sabe fica em branco");
        t.Find("[data-acao=abrir-guia]").GetAttribute("href").Should().StartWith("faturamento/guias?guia=");

        NaFila(t, () => t.Find("[data-acao=informar]").Click());
        Esperar(t, () => t.FindAll("#au-senha-erro").Count == 1);
        t.Find("#au-senha-erro").TextContent.Should().Be("Informe a senha da autorização (está no portal).");
        Numeros(t).Should().Equal(["1", "0", "1", "1"], "recusa não grava nada");

        NaFila(t, () => t.Find("#au-senha").Input("A7751190"));
        NaFila(t, () => t.Find("#au-data").Change("13/11/2026"));
        NaFila(t, () => t.Find("[data-acao=informar]").Click());
        Esperar(t, () => t.FindAll("#au-data-erro").Count == 1);
        t.Find("#au-data-erro").TextContent.Should().Be("A data da autorização não pode ser futura.");

        NaFila(t, () => t.Find("#au-data").Change("09/11/2026"));
        NaFila(t, () => t.Find("#au-validade").Change("01/11/2026"));
        NaFila(t, () => t.Find("[data-acao=informar]").Click());
        Esperar(t, () => t.FindAll("#au-validade-erro").Count == 1);
        t.Find("#au-validade-erro").TextContent.Should().StartWith("A validade da senha não pode ser antes da data da autorização");

        NaFila(t, () => t.Find("#au-validade").Change("30/11/2026"));
        NaFila(t, () => t.Find("[data-acao=informar]").Click());
        Esperar(t, () => Numeros(t).SequenceEqual(["0", "0", "1", "2"]));
        Services.GetRequiredService<Notificacoes>().Itens[^1].Texto.Should().Be("Autorização informada. Guia 159, Lucas Henrique Barros.");
        var linha = t.Find("tr[data-guia-numero='159']");
        linha.GetAttribute("data-autorizacao").Should().Be("em-dia");
        linha.GetAttribute("aria-selected").Should().Be("true", "a guia continua escolhida depois de gravar");
        linha.TextContent.Should().Contain("A7751190").And.Contain("válida até 30/11/2026");
        t.FindAll("[data-detalhe] [data-pendencia]").Should().BeEmpty();
        t.Find("[data-acao=informar]").TextContent.Should().Be("Atualizar senha");

        // A mesma guia, na trilha e na conferência de Guias: a pendência de autorização saiu.
        var banco = Services.GetRequiredService<BancoDasGuiasDaPrevia>();
        var guia = banco.Guias.Single(g => g.Numero == 159);
        banco.Pendencias(guia).Should().BeEmpty();
        banco.Historico[guia.Id][^1].Frase.Should().Be("Autorização da guia 159 informada: de 09/11/2026, válida até 30/11/2026");
    }

    [Fact]
    public async Task Contador_do_menu_soma_sem_senha_vencidas_e_vencendo()
    {
        (await Services.GetRequiredService<IContagensDoMenu>().LerAsync())["autorizacoes"].Should().Be(2);
        var fila = await Services.GetRequiredService<IAutorizacoesNaTela>().ListarAsync();
        var semSenha = fila.Itens.Single(l => l.Situacao == SituacaoDaAutorizacao.SemSenha);
        (await Services.GetRequiredService<IAutorizacoesNaTela>().InformarAsync(semSenha.GuiaId, new DadosDaAutorizacao("A7751190", new DateOnly(2026, 11, 9), new DateOnly(2026, 12, 20)))).Ok.Should().BeTrue();
        (await Services.GetRequiredService<IContagensDoMenu>().LerAsync())["autorizacoes"].Should().Be(1);
    }
}

public class AutorizacoesSoLeituraTests : ContextoDasTelas
{
    [Fact]
    public void Quem_so_ve_nao_tem_o_formulario_da_senha()
    {
        Services.AddScoped<IUsuarioAtual, SoVeOFaturamento>();
        var t = RenderComponent<Autorizacoes>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count == 3);
        NaFila(t, () => t.Find("tr[data-guia-numero='159']").Click());
        t.FindAll("[data-acao=informar], #au-senha").Should().BeEmpty();
        t.FindAll("[data-acao=abrir-guia]").Should().ContainSingle();
    }
}

/// <summary>
/// A tela Glosas e recursos sobre a prévia (hoje: 12/11/2026). Em recurso: 144 (venceu há 2 dias), 143 (vence em 3 dias),
/// 145 (faltam 25 dias) e 148 (convênio sem prazo cadastrado). Perda: 151.
/// </summary>
public class GlosasTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Glosas> Abrir()
    {
        var t = RenderComponent<Glosas>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        return t;
    }

    private static string[] Abas(IRenderedFragment t) => t.FindAll(".segmentado--abas [role=tab]").Select(a => a.TextContent.Replace(" ", "", StringComparison.Ordinal)).ToArray();

    private static string[] Guias(IRenderedFragment t) => t.FindAll("tr[data-linha]").Select(l => l.GetAttribute("data-guia-numero")!).ToArray();

    [Fact]
    public void Abre_no_que_pede_acao_com_os_numeros_somados_das_guias_e_o_prazo_de_cada_uma()
    {
        var t = Abrir();
        t.Find("h1").TextContent.Should().Be("Glosas e recursos");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle();
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Glosado em novembro", "Em recurso", "Prazo vencendo", "Perdas em 2026");
        t.Find("[data-numero=mes]").TextContent.Should().Contain("120,75").And.Contain("2 guias");
        t.Find("[data-numero=recurso]").TextContent.Should().Contain("252,83").And.Contain("4 guias em 3 convênios");
        t.Find("[data-numero=vencendo] [data-conta]").TextContent.Should().Be("1");
        string.Join(' ', t.Find("[data-numero=vencendo] .indicador__apoio").TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Should().Be("em até 5 dias · 1 já vencido");
        t.Find("[data-numero=perdas]").TextContent.Should().Contain("131,90").And.Contain("1 guia");
        t.Find("[data-sem-prazo]").TextContent.Should().Contain("1 guia em recurso é de convênio sem prazo de recurso cadastrado");
        t.Find("[data-sem-prazo] a").GetAttribute("href").Should().Be("configuracao/convenios");

        Abas(t).Should().Equal("Para agir2", "Todas em recurso4", "Dadas como perda1");
        t.Find("#aba-agir").GetAttribute("aria-selected").Should().Be("true");
        Guias(t).Should().Equal("144", "143");
        t.FindAll("tr[data-linha] .selo").Select(s => s.TextContent).Should().Equal("Venceu há 2 dias", "Vence em 3 dias");
        t.Find("tr[data-guia-numero='144']").TextContent.Should().Contain("Marta Coelho Dias").And.Contain("Convênio Fictício B · Falta o pedido médico").And.Contain("12,08").And.Contain("até 10/11/2026");
        t.Find("[data-total-da-lista]").TextContent.Should().Contain("132,08");

        NaFila(t, () => t.Find("#aba-recurso").Click());
        Guias(t).Should().Equal("144", "143", "145", "148");
        t.FindAll("tr[data-linha] .selo").Select(s => s.TextContent).Should().Equal("Venceu há 2 dias", "Vence em 3 dias", "Faltam 25 dias", "Prazo não informado");
        NaFila(t, () => t.Find("#aba-perdas").Click());
        Guias(t).Should().Equal("151");
        t.Find("tr[data-linha]").TextContent.Should().Contain("Perda aprovada").And.Contain("em 31/10/2026");

        // Só o que o motor garante: nada de envio de recurso, etapas, justificativa ou valor recuperado.
        t.Markup.Should().NotContain("Enviar recurso").And.NotContain("Recuperado").And.NotContain("Justificativa").And.NotContain("Etapa do recurso");
        t.FindAll(".botao--principal").Should().BeEmpty("a tela não tem ação principal que o código sustente");
    }

    [Fact]
    public void Painel_mostra_motivo_valores_prazo_e_historico_e_convenio_sem_prazo_diz_que_nao_foi_informado()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("tr[data-guia-numero='143']").Click());
        Esperar(t, () => t.FindAll("[data-detalhe] [data-historico] li").Count > 0);
        t.Find("[data-detalhe] h2").TextContent.Should().Be("Paulo Sérgio Antunes");
        var dados = t.Find("[data-dados-da-glosa]").TextContent;
        dados.Should().Contain("Cobrança em duplicidade").And.Contain("16/10/2026").And.Contain("15/11/2026");
        t.FindAll("[data-dados-da-glosa] dd").Select(d => d.TextContent).Should().ContainInOrder(Formato.Dinheiro(120m), Formato.Dinheiro(0m), Formato.Dinheiro(120m));
        t.FindAll("[data-historico] li").Select(l => l.TextContent).Should().Contain(f => f.Contains("glosada em", StringComparison.Ordinal) && f.Contains("vai para recurso", StringComparison.Ordinal));
        t.Find("[data-acao=perda]").TextContent.Should().Be("Dar como perda");
        t.Find("[data-acao=perda]").ClassList.Should().NotContain("botao--principal");
        t.Find("[data-acao=abrir-guia]").GetAttribute("href").Should().Be($"faturamento/guias?guia={t.Find("tr[data-guia-numero='143']").GetAttribute("data-linha")}");

        NaFila(t, () => t.Find("#aba-recurso").Click());
        NaFila(t, () => t.Find("tr[data-guia-numero='148']").Click());
        Esperar(t, () => t.Find("[data-detalhe] h2").TextContent == "Vera Lúcia Pacheco");
        t.Find("[data-prazo-do-recurso]").TextContent.Should().Be("Não informado no cadastro do convênio", "sem prazo cadastrado, a tela não inventa um");

        NaFila(t, () => t.Find("#aba-perdas").Click());
        NaFila(t, () => t.Find("tr[data-guia-numero='151']").Click());
        Esperar(t, () => t.FindAll("[data-motivo-da-perda]").Count == 1);
        t.Find("[data-dados-da-glosa]").TextContent.Should().Contain("O prazo de envio da operadora já tinha passado").And.Contain("Marina Albuquerque, em 31/10/2026");
        t.FindAll("[data-acao=perda]").Should().BeEmpty("perda já dada não se dá de novo");
    }

    [Fact]
    public async Task Dar_como_perda_pede_confirmacao_em_modal_com_motivo_e_tira_a_guia_do_recurso()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("tr[data-guia-numero='144']").Click());
        t.FindAll(".sobreposto").Should().BeEmpty();
        NaFila(t, () => t.Find("[data-acao=perda]").Click());
        var modal = t.Find(".sobreposto [role=alertdialog]");
        modal.ClassList.Should().Contain("modal--dialogo", "ação sem volta abre em modal de confirmação, nunca em pop-out");
        modal.TextContent.Should().Contain("Dar a glosa como perda?").And.Contain("Marta Coelho Dias, guia 144").And.Contain("12,08").And.Contain("Não tem volta.");

        NaFila(t, () => t.Find("[data-acao=confirmar-perda]").Click());
        Esperar(t, () => t.FindAll("#perda-motivo-erro").Count == 1);
        t.Find("#perda-motivo-erro").TextContent.Should().Be("Diga por que a glosa vai ser dada como perda.");
        Abas(t).Should().Equal(["Para agir2", "Todas em recurso4", "Dadas como perda1"], "recusa não grava nada");

        NaFila(t, () => t.Find("#perda-motivo").Input("Pedido médico não foi localizado"));
        NaFila(t, () => t.Find("[data-acao=confirmar-perda]").Click());
        Esperar(t, () => Abas(t).SequenceEqual(["Para agir1", "Todas em recurso3", "Dadas como perda2"]));
        t.FindAll(".sobreposto").Should().BeEmpty();
        Guias(t).Should().Equal("143");
        t.FindAll("[data-detalhe]").Should().BeEmpty("a guia saiu da aba: o painel não fica preso a ela");
        Services.GetRequiredService<Notificacoes>().Itens[^1].Texto.Should().StartWith("Glosa dada como perda. Guia 144");
        t.Find("[data-numero=perdas]").TextContent.Should().Contain("143,98").And.Contain("2 guias");

        var banco = Services.GetRequiredService<BancoDasGuiasDaPrevia>();
        var guia = banco.Guias.Single(g => g.Numero == 144);
        (guia.Situacao, guia.MotivoDaPerda, guia.PerdaAprovadaPorNome).Should().Be((SituacaoDaGuia.Perda, "Pedido médico não foi localizado", BancoDaPrevia.Usuaria));
        (await Services.GetRequiredService<IContagensDoMenu>().LerAsync())["glosas"].Should().Be(1, "o contador do menu: em recurso com prazo vencendo ou vencido");

        // Cancelar fecha o modal sem gravar.
        NaFila(t, () => t.Find("tr[data-guia-numero='143']").Click());
        NaFila(t, () => t.Find("[data-acao=perda]").Click());
        NaFila(t, () => t.FindAll(".sobreposto .flutua__pe button").First(b => b.TextContent.Trim() == "Cancelar").Click());
        t.FindAll(".sobreposto").Should().BeEmpty();
        banco.Guias.Single(g => g.Numero == 143).Situacao.Should().Be(SituacaoDaGuia.EmRecurso);
    }
}

public class GlosasSoLeituraTests : ContextoDasTelas
{
    [Fact]
    public void Quem_nao_aprova_perda_ve_a_glosa_e_o_aviso_de_que_a_perda_e_da_gestora()
    {
        Services.AddScoped<IUsuarioAtual, SoVeOFaturamento>();
        var t = RenderComponent<Glosas>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count == 2);
        NaFila(t, () => t.Find("tr[data-guia-numero='143']").Click());
        t.FindAll("[data-acao=perda]").Should().BeEmpty();
        t.Find("[data-so-gestora]").TextContent.Should().Be("Dar uma glosa como perda pede a aprovação da gestora.");
    }
}

/// <summary>A entrada manual de glosa na frase de pagamento de Guias: valor menor pede o motivo e leva a guia para recurso.</summary>
public class GlosaNaTelaGuiasTests : ContextoDasTelas
{
    [Fact]
    public async Task Pagamento_menor_que_a_guia_pede_o_motivo_junto_do_campo_e_a_guia_vai_para_recurso()
    {
        var t = RenderComponent<Guias>();
        Esperar(t, () => t.FindAll("li[data-guia]").Count > 0);
        NaFila(t, () => t.Find("li[data-guia-numero='146'] .titulo__nome").Click());
        Esperar(t, () => t.FindAll("[data-frase-pagamento]").Count == 1);
        t.FindAll("[data-motivo-da-glosa]").Should().BeEmpty("com o valor inteiro não há glosa nem motivo a pedir");
        t.Find("[data-acao=confirmar-pagamento]").TextContent.Should().Be("Registrar pagamento");

        NaFila(t, () => t.Find("#pg-valor").Change("200,00"));
        t.Find("#pg-motivo").Should().NotBeNull();
        t.Find("[data-frase-pagamento]").ParentElement!.TextContent.Should().Contain($"Faltam {Formato.Dinheiro(17.40m)}: a guia vai para recurso.");
        t.Find("[data-acao=confirmar-pagamento]").TextContent.Should().Be("Registrar pagamento com glosa", "a tela diz o que o clique faz");

        NaFila(t, () => t.Find("[data-acao=confirmar-pagamento]").Click());
        Esperar(t, () => t.FindAll("#pg-motivo-erro").Count == 1);
        t.Find("#pg-motivo-erro").TextContent.Should().Be("Informe o motivo da glosa (está no demonstrativo da operadora).");
        t.FindAll("[data-detalhe] p.erro-msg[role=alert]").Should().BeEmpty("o erro do motivo fica junto do campo, uma vez só");
        var banco = Services.GetRequiredService<BancoDasGuiasDaPrevia>();
        var guia = banco.Guias.Single(g => g.Numero == 146);
        guia.Situacao.Should().Be(SituacaoDaGuia.Baixada, "recusa não grava nada");

        NaFila(t, () => t.Find("#pg-motivo").Input("Sessão além da quantidade autorizada"));
        NaFila(t, () => t.Find("[data-acao=confirmar-pagamento]").Click());
        Esperar(t, () => guia.Situacao == SituacaoDaGuia.EmRecurso && t.FindAll("[data-frase-pagamento]").Count == 0);
        Services.GetRequiredService<Notificacoes>().Itens[^1].Texto.Should().Be($"Glosa de {Formato.Dinheiro(17.40m)} registrada: a guia foi para recurso.");
        (guia.ValorPago, guia.ValorGlosado, guia.MotivoDaGlosa, guia.RetornoEm).Should().Be((200m, 17.40m, "Sessão além da quantidade autorizada", new DateOnly(2026, 11, 12)));
        banco.Historico[guia.Id][^1].Should().Match<CDML.Aplicacao.Financeiro.EventoDoHistorico>(e => e.Frase.Contains("glosada em") && e.Motivo == "Sessão além da quantidade autorizada");

        // A glosa lançada aparece em Glosas e recursos, com o prazo do convênio A (30 dias).
        var fila = await Services.GetRequiredService<IGlosasNaTela>().ListarAsync();
        fila.Itens.Single(l => l.Numero == 146).Should().Match<LinhaDeGlosa>(l => l.ValorGlosado == 17.40m && l.PrazoDoRecurso == new DateOnly(2026, 12, 12) && !l.PedeAcao);
    }
}
