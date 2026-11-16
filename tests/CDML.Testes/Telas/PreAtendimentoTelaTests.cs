using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// O pré-atendimento sobre a prévia (o motor de verdade sobre dados fictícios; hoje é quinta, 12/11/2026, 10h): o esqueleto da
/// v6, as confirmações pelo WhatsApp (sem fila de ligações: decisão do dono, 15/11/2026), os pedidos dos pacientes resolvidos de
/// ponta a ponta (cancelar com a vaga, manter), o envio desligado dito na tela, as autorizações com o erro junto do campo e a
/// ligação recebida, que mora uma vez só (na moldura). A regra é do motor (WhatsAppNoBancoTests, PreAtendimentoNoBancoTests).
/// </summary>
public class PreAtendimentoTelaTests : ContextoDasTelas
{
    private IRenderedComponent<PreAtendimento> Abrir(string? aba = null)
    {
        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        nav.NavigateTo(aba is null ? "recepcao/pre-atendimento" : $"recepcao/pre-atendimento?aba={aba}");
        var t = RenderComponent<PreAtendimento>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        return t;
    }

    private static string Rotulo(AngleSharp.Dom.IElement aba) => new string(aba.TextContent.TakeWhile(c => !char.IsDigit(c)).ToArray()).Trim();

    [Fact]
    public void Confirmacoes_tem_o_esqueleto_da_v6_o_estado_de_cada_horario_e_nenhuma_fila_de_ligacoes()
    {
        var t = Abrir();
        t.Find("h1").TextContent.Should().Be("Pré-atendimento");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle();
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Confirmados", "Pedidos dos pacientes", "Não receberam", "Autorizações");
        t.FindAll(".segmentado--abas [role=tab]").Select(Rotulo).Should().Equal("Confirmações", "Pedidos dos pacientes", "Autorizações", "Exames em parceria", "Ligações");
        t.Find("[data-dia-confirmacao]").GetAttribute("data-dia-confirmacao").Should().Be("2026-11-13", "o próximo dia útil");
        t.FindAll("[data-progresso]").Should().ContainSingle();
        var estados = DeTodasAsPaginas(t, x => x.FindAll("[data-estado-da-confirmacao]").Select(e => e.GetAttribute("data-estado-da-confirmacao"))).ToList();
        estados.Should().Contain(["PediuCancelar", "PediuRemarcar", "SemResposta", "NaoEnviada", "NaoSei", "SemConsentimento", "SemCelular", "Confirmado"]);
        estados.IndexOf("PediuCancelar").Should().BeLessThan(estados.IndexOf("SemResposta"), "o que pede a secretária vem primeiro");
        IrParaAPagina(t, 1);
        t.FindAll("[data-envio-desligado]").Should().BeEmpty("a prévia simula o envio ligado");
        t.Markup.Should().NotContain("R$", "a recepção não vê dinheiro");
        t.Markup.Should().NotContainAny("Não atendeu", "Deixei recado", "Número errado", "Ligar de novo", "roteiro");
        t.FindAll(".botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Atender ligação");

        NaFila(t, () => t.FindAll("[data-estado-da-confirmacao=PediuCancelar]")[0].ParentElement!.Click());
        Esperar(t, () => t.FindAll("[data-acao=abrir-pedido]").Count == 1);
        t.Find("[data-explicacao]").TextContent.Should().Contain("continua marcado");
        NaFila(t, () => t.Find("[data-acao=abrir-pedido]").Click());
        Esperar(t, () => t.FindAll("[data-pedido-do-paciente]").Count == 1);
    }

    [Fact]
    public void Pedido_de_cancelar_e_resolvido_de_ponta_a_ponta_com_confirmacao_e_a_vaga_aberta()
    {
        var camada = RenderComponent<CamadaDeDialogos>();
        var t = Abrir("pedidos");
        var abertos = t.FindAll("tr[data-linha]").Count;
        NaFila(t, () => t.FindAll("[data-pedido=PediuCancelar]")[0].ParentElement!.Click());
        Esperar(t, () => t.FindAll("[data-acao=cancelar-horario]").Count == 1);
        t.FindAll(".detalhe__pe .botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Cancelar o horário");
        t.FindAll("[data-acao=manter]").Should().ContainSingle();

        NaFila(t, () => t.Find("[data-acao=cancelar-horario]").Click());
        Esperar(t, () => Services.GetRequiredService<Dialogos>().Atual is not null);
        Services.GetRequiredService<Dialogos>().Atual!.Texto.Should().Contain("O paciente pediu pelo WhatsApp.");
        camada.WaitForElement("[data-sim]").Click();

        var notificacoes = Services.GetRequiredService<Notificacoes>();
        Esperar(t, () => notificacoes.Itens.Any(n => n.Texto.Contains("Horário cancelado", StringComparison.Ordinal)));
        Esperar(t, () => t.FindAll("tr[data-linha]").Count == abertos - 1);
        Esperar(t, () => t.FindAll("[data-flutuante=vaga-aberta]").Count == 1);
    }

    [Fact]
    public void Falei_com_o_paciente_mantem_e_o_pedido_sai_da_lista()
    {
        var t = Abrir("pedidos");
        var abertos = t.FindAll("tr[data-linha]").Count;
        NaFila(t, () => t.FindAll("[data-pedido=PediuRemarcar]")[0].ParentElement!.Click());
        Esperar(t, () => t.FindAll("[data-acao=remarcar]").Count == 1);
        t.Find("[data-acao=remarcar]").GetAttribute("href").Should().StartWith("recepcao/agenda?acao=remarcar&ag=").And.Contain("&dia=2026-11-13");
        NaFila(t, () => t.Find("[data-acao=manter]").Click());
        var notificacoes = Services.GetRequiredService<Notificacoes>();
        Esperar(t, () => notificacoes.Itens.Any(n => n.Texto.Contains("continua marcado", StringComparison.Ordinal)));
        Esperar(t, () => t.FindAll("tr[data-linha]").Count == abertos - 1);
    }

    [Fact]
    public async Task Com_o_envio_desligado_a_tela_diz_isso_e_nada_finge_confirmacao()
    {
        (await Services.GetRequiredService<IWhatsAppNaTela>().SalvarAsync(false, new TimeOnly(10, 0), false)).Ok.Should().BeTrue();
        var t = Abrir();
        t.Find("[data-envio-desligado]").TextContent.Should().Contain("está desligado");
        t.Find("[data-numero=nao-receberam]").TextContent.Should().Contain("desligado");
        var estados = DeTodasAsPaginas(t, x => x.FindAll("[data-estado-da-confirmacao]").Select(e => e.GetAttribute("data-estado-da-confirmacao")));
        estados.Should().NotContain("VaiSair", "desligado, nada vai sair");
        estados.Should().Contain("EnvioDesligado");
    }

    [Fact]
    public void Autorizacao_sem_senha_recusa_junto_do_campo_e_nada_e_gravado()
    {
        var t = Abrir("autorizacoes");
        t.Markup.Should().Contain("A pedir");
        NaFila(t, () => t.FindAll("tr[data-linha]")[0].Click());
        Esperar(t, () => t.FindAll("[data-acao=ja-autorizada]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=ja-autorizada]").Click());
        Esperar(t, () => t.FindAll("[data-acao=registrar-autorizada]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=registrar-autorizada]").Click());
        Esperar(t, () => t.Markup.Contains("Informe a senha da autorização", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_ligacao_abre_pela_porta_mostra_o_paciente_e_pede_o_motivo()
    {
        var painel = RenderComponent<AtenderLigacao>();
        painel.FindAll("[data-flutuante=ligacao]").Should().BeEmpty("fechado até o telefone tocar");
        var porta = Services.GetRequiredService<PortaDaLigacao>();
        var paciente = (await Services.GetRequiredService<IPreAtendimentoNaTela>().AutorizacoesAsync()).Itens[0].Agendamento.PacienteId;
        await painel.InvokeAsync(() => porta.Abrir(paciente));
        Esperar(painel, () => painel.FindAll("[data-paciente-ao-telefone]").Count == 1);
        painel.FindAll("[data-proximos] [data-horario]").Should().NotBeEmpty();
        painel.FindAll("[data-pendencia]").Should().NotBeEmpty("a autorização a pedir aparece na ligação");
        painel.Markup.Should().NotContain("R$");

        NaFila(painel, () => painel.Find("[data-acao=registrar-ligacao]").Click());
        Esperar(painel, () => painel.Markup.Contains("Escolha por que a pessoa ligou.", StringComparison.Ordinal));
        NaFila(painel, () => painel.FindAll("[data-motivos-da-ligacao] input")[4].Change(true));
        NaFila(painel, () => painel.Find("[data-acao=registrar-ligacao]").Click());
        var notificacoes = Services.GetRequiredService<Notificacoes>();
        Esperar(painel, () => notificacoes.Itens.Any(n => n.Texto.StartsWith("Ligação registrada: convênio", StringComparison.Ordinal)));
        painel.FindAll("[data-flutuante=ligacao]").Should().BeEmpty("registrada, o painel fecha");
    }

    [Fact]
    public void Exames_em_parceria_lista_a_guia_de_cada_pedido_e_o_pedido_novo_gera_o_rascunho_sem_mostrar_valor()
    {
        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        nav.NavigateTo("recepcao/pre-atendimento?aba=parceria");
        var t = RenderComponent<PreAtendimento>();
        Esperar(t, () => t.FindAll("[data-pedido-parceria]").Count == 2);
        t.Find("#aba-parceria").TextContent.Should().Contain("Exames em parceria").And.Contain("2");
        t.FindAll("[data-guia]").Select(g => g.GetAttribute("data-guia")).Should().BeEquivalentTo(["900201", "900202"]);
        t.Markup.Should().Contain("Aguarda autorização", "a Costa Verde exige autorização: a guia sem senha está na fila do faturamento");
        t.FindAll(".botao--principal").Select(b => b.TextContent.Trim()).Should().ContainSingle().Which.Should().Be("Pedir exame em parceria", "uma ação principal por vista");

        NaFila(t, () => t.Find("[data-acao=pedir-parceria-topo]").Click());
        Esperar(t, () => t.FindAll("#ep-busca").Count == 1);
        t.FindAll("#pp-exame option").Select(o => o.TextContent).Should().Contain("Mamografia").And.NotContain("Psicomotricidade", "sem convênio ligado não se pede");
        t.Find("[data-flutuante=pedido-parceria]").TextContent.Should().Contain("1 exame(s) em parceria ainda sem convênio ligado");

        NaFila(t, () => t.Find("[data-acao=pedir-parceria]").Click());
        Esperar(t, () => t.FindAll("#pp-exame-erro").Count == 1);
        t.Find("#pp-exame-erro").TextContent.Should().Be("Escolha o exame.");

        t.Find("#ep-busca").Input("Lucas Henrique");
        Esperar(t, () => t.FindAll("[data-achado]").Count > 0);
        NaFila(t, () => t.FindAll("[data-achado]")[0].Click());
        var mamografia = t.FindAll("#pp-exame option").Single(o => o.TextContent == "Mamografia").GetAttribute("value")!;
        NaFila(t, () => t.Find("#pp-exame").Change(mamografia));
        Esperar(t, () => t.FindAll("#pp-convenio").Count == 1);
        var aurora = t.FindAll("#pp-convenio option").Single(o => o.TextContent == "Aurora Saúde").GetAttribute("value")!;
        NaFila(t, () => t.Find("#pp-convenio").Change(aurora));
        Esperar(t, () => t.Find("#pp-carteirinha").GetAttribute("value") == "AUR-0042-5523");
        t.FindAll("[data-preparo]").Should().ContainSingle("o preparo do exame para ler ao paciente");
        t.FindAll("[data-exige-autorizacao]").Should().BeEmpty("a Aurora não exige autorização");

        NaFila(t, () => t.Find("[data-acao=pedir-parceria]").Click());
        Esperar(t, () => t.FindAll("[data-pedido-parceria]").Count == 3);
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto.StartsWith("Pedido registrado: rascunho da guia", StringComparison.Ordinal));
        t.Markup.Should().NotContain("R$", "a recepção não vê o valor da guia");
    }
}
