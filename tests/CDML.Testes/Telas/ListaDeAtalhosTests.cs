using Bunit;
using CDML.Web.Moldura;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>A tecla "?" abre a lista dos atalhos: os da moldura, os das listas e o "G e a letra" só das telas que a pessoa vê.</summary>
public class ListaDeAtalhosTests : ContextoDasTelas
{
    [Fact]
    public void Mostra_o_G_e_a_letra_so_das_telas_que_a_pessoa_ve()
    {
        IReadOnlyList<GrupoDoMenu> soRecepcao = [MenuDoSistema.Grupos.Single(g => g.Titulo == "Recepção")];
        var t = RenderComponent<ListaDeAtalhos>(p => p.Add(x => x.Aberto, true).Add(x => x.Grupos, soRecepcao));
        t.Find("[data-atalho-de=recepcao]").TextContent.Should().Be("Recepção do dia");
        t.FindAll("[data-atalho-de]").Select(d => d.TextContent).Should().Equal(["Recepção do dia", "Agenda", "Pacientes", "Entradas e saídas"]);
        t.Markup.Should().NotContain("Meu dia", "quem não vê o consultório não recebe o atalho dele");
        t.Markup.Should().Contain("Ctrl").And.Contain("Esta lista");
        t.Find("[data-atalho-n]").TextContent.Should().StartWith("O botão principal da tela");
    }
}
