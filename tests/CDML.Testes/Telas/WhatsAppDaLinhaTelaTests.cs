using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Relacionamento;
using CDML.Dominio.Recepcao;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v100 (dono, 01/12/2026), a tela: na Recepção do dia, cada horário aberto tem "Enviar confirmação" e "Confirmar presença", links
/// wa.me para o celular do paciente numa aba nova (o sistema nunca envia nada); sem celular, desligados com o motivo à vista; o
/// clique grava a trilha e a linha mostra o selo. Sobre a prévia (o motor de verdade sobre dados fictícios).
/// </summary>
public class WhatsAppDaLinhaTelaTests : ContextoDasTelas
{
    private IRenderedComponent<RecepcaoDoDia> Recepcao()
    {
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("[data-whatsapp-da-linha] [data-whatsapp-menu]").Count > 0);
        return t;
    }

    [Fact]
    public void Cada_horario_aberto_tem_os_dois_links_wa_me_com_o_numero_e_o_texto_prontos()
    {
        var t = Recepcao();
        // CI da v99 (768): na linha, UM botão-ícone; o menu dele traz os dois links.
        t.FindAll("[data-whatsapp-da-linha] a[data-whatsapp]").Should().BeEmpty("fechado, o menu não ocupa a linha");
        var menus = t.FindAll("[data-whatsapp-menu]");
        NaFila(t, () => menus[0].Click());
        Esperar(t, () => t.FindAll("[data-whatsapp-da-linha] a[data-whatsapp]").Count == 2);
        var links = t.FindAll("[data-whatsapp-da-linha] a[data-whatsapp]");
        links.Should().NotBeEmpty("a prévia tem pacientes com celular marcados hoje");
        links.Should().OnlyContain(l => l.GetAttribute("href")!.StartsWith("https://wa.me/55", StringComparison.Ordinal)
            && l.GetAttribute("target") == "_blank" && l.GetAttribute("rel")!.Contains("noopener"));
        links.Select(l => l.GetAttribute("data-whatsapp")).Distinct().Should().BeEquivalentTo(["aviso", "pedido"]);
        links.Should().OnlyContain(l => !Uri.UnescapeDataString(l.GetAttribute("href")!).Contains("{{"), "nenhuma chave chega ao paciente");
        t.FindAll("tr[data-concluida] [data-whatsapp]").Should().BeEmpty("quem já chegou, faltou ou foi atendido não recebe confirmação");
    }

    [Fact]
    public void O_clique_grava_a_trilha_e_a_linha_mostra_o_selo()
    {
        var t = Recepcao();
        var id = t.FindAll("[data-whatsapp-menu]")[0].Closest("[data-whatsapp-da-linha]")!.GetAttribute("data-whatsapp-da-linha");
        NaFila(t, () => t.Find($"[data-whatsapp-da-linha='{id}'] [data-whatsapp-menu]").Click());
        Esperar(t, () => t.FindAll($"[data-whatsapp-da-linha='{id}'] a[data-whatsapp=pedido]").Count == 1);
        NaFila(t, () => t.Find($"[data-whatsapp-da-linha='{id}'] a[data-whatsapp=pedido]").Click());
        Esperar(t, () => t.FindAll($"[data-whatsapp-da-linha='{id}'] [data-whatsapp-enviado=pedido]").Count == 1);
        t.Find($"[data-whatsapp-da-linha='{id}'] [data-whatsapp-enviado]").TextContent.Should().Contain("Pedido enviado");
        t.FindAll($"[data-whatsapp-da-linha='{id}'] a[data-whatsapp]").Should().BeEmpty("escolhido o item, o menu fecha");
    }

    [Fact]
    public void Sem_celular_os_botoes_ficam_desligados_com_o_motivo_e_sem_link()
    {
        var a = new AgendamentoNaTela(Guid.NewGuid(), Guid.NewGuid(), "Paciente Sem Celular", "(11) 3333-4444", Guid.NewGuid(), "Dra. Exemplo",
            new DateOnly(2026, 11, 12), new TimeOnly(11, 0), new TimeOnly(11, 30), TipoDeAgendamento.Consulta, null, null, false, SituacaoDoAgendamento.Agendado,
            null, null, null, null, GuiaDoAtendimento.NaoSeAplica, null, null, null, null, null, 0);
        var c = RenderComponent<WhatsAppDaLinha>(p => p.Add(x => x.Agendamento, a).Add(x => x.Textos, new TextosDoBalcao("Clínica Exemplo", null)));
        c.FindAll("a").Should().BeEmpty("nunca um wa.me sem número");
        c.FindAll("[data-whatsapp-menu]").Should().BeEmpty("sem celular, não há menu para abrir");
        // CI da v99: só o ícone apagado com a dica, sem texto na linha.
        var sem = c.Find("[data-whatsapp-sem-celular]");
        sem.GetAttribute("title").Should().Be("Sem celular no cadastro");
        sem.TextContent.Trim().Should().BeEmpty();
    }
}
