using Bunit;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// Os pedidos de agendamento do portal na prévia (dono, 22/11/2026; dados fictícios; quinta, 12/11/2026, 10h): a lista com as
/// abas e o pedido esperando, o pop-out grande com a decisão (aceitar vira o horário; recusar pede o motivo), o bloco
/// "Pedido do portal" na agenda e o número na Recepção do dia. A regra é do motor (PedidoPeloPortalNoBancoTests).
/// </summary>
public class PedidosDoPortalTelaTests : ContextoDasTelas
{
    private IRenderedComponent<PedidosDoPortal> Abrir()
    {
        var t = RenderComponent<PedidosDoPortal>();
        Esperar(t, () => t.FindAll("tr[data-pedido]").Count > 0);
        return t;
    }

    [Fact]
    public void A_lista_mostra_os_que_esperam_e_o_pedido_abre_com_a_decisao_no_pe()
    {
        var t = Abrir();
        var abas = t.FindAll("[role=tab]").Select(a => new string(a.TextContent.TakeWhile(ch => !char.IsAsciiDigit(ch)).ToArray()).Trim()).ToList();
        abas.Should().Equal("Esperando você", "Propostas ao paciente", "Todos");
        t.FindAll("tr[data-pedido]").Should().HaveCount(2, "a prévia semeia dois pedidos esperando a recepção")
            .And.OnlyContain(l => l.GetAttribute("data-estado") == "Pendente");
        t.Markup.Should().NotContain("R$", "o pedido não tem conta prevista");

        NaFila(t, () => t.FindAll("tr[data-pedido]")[0].Click());
        Esperar(t, () => t.FindAll("[data-pedido-do-portal]").Count == 1);
        t.FindAll("[data-reservado-ate]").Should().ContainSingle();
        t.FindAll("[data-aceitar-com] select").Should().HaveCount(2, "aceitar já vem com o profissional e o tipo pedidos; a recepção troca só a exceção");
        t.FindAll("[data-acao=aceitar], [data-acao=propor], [data-acao=recusar]").Should().HaveCount(3);

        NaFila(t, () => t.Find("[data-acao=aceitar]").Click());
        Esperar(t, () => t.FindAll("tr[data-pedido]").Count == 1);
        NaFila(t, () => t.FindAll("[role=tab]").First(a => a.TextContent.StartsWith("Todos", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("tr[data-estado=Aceito]").Count == 1);
    }

    [Fact]
    public void Recusar_pede_o_motivo_que_o_paciente_ve()
    {
        var t = Abrir();
        NaFila(t, () => t.FindAll("tr[data-pedido]")[0].Click());
        Esperar(t, () => t.FindAll("[data-acao=recusar]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=recusar]").Click());
        Esperar(t, () => t.FindAll("[data-campo-motivo]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=confirmar-recusa]").Click());
        Esperar(t, () => t.Markup.Contains("Escreva o motivo", StringComparison.Ordinal));
        NaFila(t, () => t.Find("[data-campo-motivo]").Input("A doutora estará em congresso"));
        NaFila(t, () => t.Find("[data-acao=confirmar-recusa]").Click());
        Esperar(t, () => t.FindAll("tr[data-pedido]").Count == 1);
    }

    [Fact]
    public void A_agenda_mostra_o_bloco_do_pedido_que_abre_a_decisao()
    {
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll(".grade-agenda__bloco").Count > 0);
        NaFila(t, () => t.Find("[data-acao=proximo]").Click());
        Esperar(t, () => t.FindAll("[data-pedido-portal]").Count > 0);
        var bloco = t.FindAll("[data-pedido-portal]")[0];
        bloco.GetAttribute("href").Should().StartWith("recepcao/pedidos-do-portal?pedido=");
        bloco.TextContent.Should().Contain("Pedido do portal");
    }

    [Fact]
    public void O_aviso_diz_quantos_esperam_e_a_recepcao_do_dia_nao_o_repete()
    {
        // Recepção simples (dono, 26/11/2026): a lista do dia não leva faixas; o pedido do portal está no contador da pílula
        // "Pedidos do portal", no sino e nos Meus recados (onde a chamada continua).
        var lista = RenderComponent<RecepcaoDoDia>();
        Esperar(lista, () => lista.FindAll("tr[data-linha]").Count > 0);
        lista.FindAll("[data-pedidos-portal-esperando]").Should().BeEmpty();
        var t = RenderComponent<ChamadaDosPedidosDoPortal>();
        Esperar(t, () => t.FindAll("[data-pedidos-portal-esperando]").Count == 1);
        t.Find("[data-pedidos-portal-esperando]").GetAttribute("data-pedidos-portal-esperando").Should().Be("2");
        t.Find("[data-acao=responder-pedidos]").GetAttribute("href").Should().Be("recepcao/pedidos-do-portal");
    }
}
