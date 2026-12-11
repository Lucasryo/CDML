using Bunit;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v118 (M7, "errei, e agora?"): a recepção acha o mesmo paciente duas vezes e não tem a mescla (é do gerente). Na ficha ela vê
/// "Pedir mescla…", aponta o duplicado e diz por quê; o pedido fica na ficha à vista. O gerente vê "Mesclar" e "Conferir e
/// mesclar" com o duplicado e o motivo já preenchidos. A regra e a pendência do gerente estão em PedidoDeMesclaNoBancoTests.
/// </summary>
public class PedidoDeMesclaTelaTests : ContextoDasTelas
{
    private void VerComo(string perfil) =>
        Services.GetRequiredService<CDML.Web.Previa.VerComoNaPrevia>().Escolher(CDML.Web.Previa.UsuarioDaPrevia.IdFixo, perfil).Should().BeTrue();

    private IRenderedComponent<Pacientes> AbrirAFicha()
    {
        var t = RenderComponent<Pacientes>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        NaFila(t, () => t.Find("#pa-busca").Input("AUR-0042-7781"));
        Esperar(t, () => t.FindAll("tr[data-linha]").Count == 1);
        NaFila(t, () => t.Find("tr[data-linha]").Click());
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-detalhe]").Count == 1);
        return t;
    }

    [Fact]
    public void A_recepcao_pede_a_mescla_com_o_motivo_e_o_pedido_fica_na_ficha_sem_mesclar()
    {
        VerComo("recepcao");
        var t = AbrirAFicha();
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-acao=pedir-mescla]").Count == 1);
        t.FindAll("[data-detalhe-grande] [data-acao=mesclar]").Should().BeEmpty("mesclar é do gerente");

        NaFila(t, () => t.Find("[data-detalhe-grande] [data-acao=pedir-mescla]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=mescla] [data-pedido-explica]").Count == 1);
        t.Find("[data-flutuante=mescla] .flutua__cab").TextContent.Should().Contain("Pedir a mescla ao gerente");
        t.FindAll("[data-acao=confirmar-mescla]").Should().BeEmpty("a recepção não tem o botão que mescla");
        t.Find("[data-acao=confirmar-pedido-de-mescla]").HasAttribute("disabled").Should().BeTrue("sem o duplicado não há o que pedir");

        NaFila(t, () => t.Find("#ep-busca").Input("José Roberto"));
        Esperar(t, () => t.FindAll("[data-achados] [data-achado]").Count > 0);
        NaFila(t, () => t.Find("[data-achados] [data-achado]").Click());
        Esperar(t, () => !t.Find("[data-acao=confirmar-pedido-de-mescla]").HasAttribute("disabled"));
        t.FindAll("[data-previsao-da-mescla]").Should().BeEmpty("o pedido não mostra a prévia do que passa: quem confere é o gerente");

        // Prova negativa: sem o motivo, o pedido é recusado junto do campo e nada fica na ficha.
        NaFila(t, () => t.Find("[data-acao=confirmar-pedido-de-mescla]").Click());
        Esperar(t, () => t.Markup.Contains("Diga por que é a mesma pessoa", StringComparison.Ordinal));
        t.FindAll("[data-flutuante=mescla] .flutua__cab").Should().ContainSingle("a recusa não fecha o pop-out");

        NaFila(t, () => t.Find("#me-motivo").Input("Cadastrada duas vezes no balcão"));
        NaFila(t, () => t.Find("[data-acao=confirmar-pedido-de-mescla]").Click());
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-pedido-de-mescla]").Count == 1);
        var aviso = t.Find("[data-detalhe-grande] [data-pedido-de-mescla]").TextContent;
        aviso.Should().Contain("José Roberto Alves").And.Contain("Cadastrada duas vezes no balcão").And.Contain("O gerente confere e mescla");
        t.FindAll("[data-acao=conferir-pedido-de-mescla]").Should().BeEmpty();
    }

    [Fact]
    public void O_gerente_ve_mesclar_e_nao_o_pedir()
    {
        VerComoMaster();
        var t = AbrirAFicha();
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-acao=mesclar]").Count == 1);
        t.FindAll("[data-detalhe-grande] [data-acao=pedir-mescla]").Should().BeEmpty("quem mescla não precisa pedir");
    }
}
