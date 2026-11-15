using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// O pré-atendimento sobre a prévia (o motor de verdade sobre dados fictícios; hoje é quinta, 12/11/2026, 10h): o esqueleto da
/// v6, a central de confirmação com o roteiro e o resultado em um clique, as autorizações com o erro junto do campo e a ligação
/// recebida, que mora uma vez só (na moldura) e registra o motivo. A regra é do motor (PreAtendimentoNoBancoTests).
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

    [Fact]
    public void Central_de_confirmacao_tem_o_esqueleto_da_v6_a_fila_e_nenhum_valor()
    {
        var t = Abrir();
        t.Find("h1").TextContent.Should().Be("Pré-atendimento");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle();
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Confirmados", "A ligar agora", "Autorizações", "Ligações hoje");
        t.FindAll(".segmentado--abas [role=tab]").Select(a => new string(a.TextContent.TakeWhile(char.IsLetter).ToArray())).Should().Equal("Confirmar", "Autorizações", "Ligações");
        t.Find("[data-dia-confirmacao]").GetAttribute("data-dia-confirmacao").Should().Be("2026-11-13", "o próximo dia útil");
        t.FindAll("[data-progresso]").Should().ContainSingle();
        t.Markup.Should().NotContain("R$", "a recepção não vê dinheiro");
        t.FindAll(".botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Atender ligação");
    }

    [Fact]
    public void Um_clique_registra_o_resultado_e_a_fila_vai_para_o_proximo()
    {
        var t = Abrir();
        var primeiro = t.FindAll("tr[data-linha]")[0].TextContent;
        NaFila(t, () => t.FindAll("tr[data-linha]")[0].Click());
        Esperar(t, () => t.FindAll("[data-roteiro] li").Count >= 2);
        t.Find("[data-roteiro] li").TextContent.Should().Contain("aqui é da recepção da clínica");
        t.FindAll(".detalhe__pe .botao--principal").Should().ContainSingle().Which.TextContent.Should().Be("Confirmou");

        NaFila(t, () => t.Find("[data-acao=confirmou]").Click());
        var notificacoes = Services.GetRequiredService<Notificacoes>();
        Esperar(t, () => notificacoes.Itens.Any(n => n.Texto.Contains("Presença confirmada", StringComparison.Ordinal)));
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0 && t.FindAll("tr[data-linha]")[0].TextContent != primeiro);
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
}
