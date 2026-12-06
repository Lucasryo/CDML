using Bunit;
using CDML.Web.Components.Layout;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.AspNetCore.Components;

namespace CDML.Testes.Telas;

/// <summary>
/// v111, a folha de atalhos (tecla "?"): o mapa único (MapaDeAtalhos), os "G e a letra" novos dos setores (G C Consultório,
/// G F Financeiro) só para quem vê o setor e sem repetir letra do menu, e a seção "Nesta tela" pelo endereço.
/// </summary>
public class MapaDeAtalhosTests : ContextoDasTelas
{
    private static List<GrupoDoMenu> Setores(params string[] titulos) => MenuDoSistema.Grupos.Where(g => titulos.Contains(g.Titulo)).ToList();

    [Fact]
    public void Nenhuma_letra_se_repete_entre_o_menu_e_os_setores()
    {
        var doMenu = MapaDeAtalhos.DoMenu(MenuDoSistema.Grupos).Select(i => char.ToUpperInvariant(i.Atalho!.Value)).ToList();
        doMenu.Should().OnlyHaveUniqueItems("cada letra do menu leva a uma tela só");
        var dosSetores = MapaDeAtalhos.DosSetores(MenuDoSistema.Grupos);
        dosSetores.Select(s => s.Teclas).Should().Equal("G C", "G F");
        dosSetores.Select(s => s.Letra).Should().NotIntersectWith(doMenu, "G C e G F não podem tomar a letra de uma função do menu");
        doMenu.Should().Contain(['R', 'A', 'P'], "G R, G A e G P já existiam e seguem valendo");
    }

    [Fact]
    public void O_atalho_do_setor_leva_a_primeira_funcao_que_a_pessoa_abre_e_so_existe_para_quem_ve_o_setor()
    {
        var tudo = MapaDeAtalhos.DosSetores(MenuDoSistema.Grupos);
        tudo.Single(s => s.Letra == 'C').Href.Should().Be(MenuDoSistema.Entrada(MenuDoSistema.Grupos.Single(g => g.Titulo == "Consultório")).Href);
        tudo.Single(s => s.Letra == 'F').Href.Should().Be(MenuDoSistema.Entrada(MenuDoSistema.Grupos.Single(g => g.Titulo == "Financeiro")).Href);

        // Prova negativa (permissão e recurso): o menu da pessoa já vem sem o setor que ela não abre ou que a clínica desligou.
        MapaDeAtalhos.DosSetores(Setores("Recepção")).Should().BeEmpty("quem só tem a Recepção não ganha G C nem G F");
        MapaDeAtalhos.DosSetores(Setores("Recepção", "Financeiro")).Select(s => s.Teclas).Should().Equal("G F");
        MapaDeAtalhos.DosSetores(MenuDoSistema.Grupos, ligado: false).Should().BeEmpty("com a folha de atalhos desligada, nada novo");

        // O setor da pessoa pode ter menos funções: o atalho leva à primeira que ELA tem.
        var soDocumentos = MenuDoSistema.VisiveisPara(e => e == "consultorio/conferir");
        MapaDeAtalhos.DosSetores(soDocumentos).Should().ContainSingle().Which.Href.Should().Be("consultorio/conferir");
    }

    [Fact]
    public void A_letra_do_menu_vence_a_do_setor()
    {
        IReadOnlyList<GrupoDoMenu> comC = [new("Consultório", "estetoscopio", "Teste", [new("consultorio", "Meu dia", "estetoscopio", Atalho: 'c')])];
        MapaDeAtalhos.DosSetores(comC).Should().BeEmpty("prova negativa: sem a conferência das letras usadas, G C teria dois destinos");
    }

    [Theory]
    [InlineData("recepcao", "N|/|J K|Enter|PageDown PageUp")]
    [InlineData("recepcao/agenda?dia=2026-12-04", "N|/|J K|Enter|PageDown PageUp")]
    [InlineData("/recepcao/pacientes", "N|/|J K|Enter|PageDown PageUp")]
    [InlineData("receber", "N|J K|Enter|PageDown PageUp")]
    [InlineData("pagar", "N")]
    [InlineData("faturamento/guias", "/")]
    [InlineData("consultorio/atendimento/7d4a2f0e-1111-4222-8333-444455556666", "Alt V|F2")]
    [InlineData("consultorio/atendimento/7d4a2f0e-1111-4222-8333-444455556666/folha", "")]
    [InlineData("indicadores", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Nesta_tela_pelo_endereco(string? caminho, string esperado) =>
        string.Join("|", MapaDeAtalhos.NestaTela(caminho).Select(a => string.Join(" ", a.Teclas))).Should().Be(esperado);

    [Fact]
    public void A_folha_tem_as_secoes_na_ordem_e_desligada_fica_como_era()
    {
        MapaDeAtalhos.Secoes(MenuDoSistema.Grupos, "recepcao").Select(s => s.Id).Should().Equal("nesta-tela", "ir", "tela", "lista", "atendimento");
        MapaDeAtalhos.Secoes(MenuDoSistema.Grupos, "indicadores").Select(s => s.Id).Should().Equal("ir", "tela", "lista", "atendimento");
        var desligada = MapaDeAtalhos.Secoes(MenuDoSistema.Grupos, "recepcao", ligado: false);
        desligada.Select(s => s.Id).Should().Equal("ir", "tela", "lista", "atendimento");
        desligada.Single(s => s.Id == "ir").Atalhos.Should().OnlyContain(a => a.Atributo == "data-atalho-de", "sem G C e G F");
        // Só entra na folha o que o navegador faz de verdade: nada de Ctrl+\ (não existe no cdml.js).
        MapaDeAtalhos.Secoes(MenuDoSistema.Grupos, "recepcao").SelectMany(s => s.Atalhos).SelectMany(a => a.Teclas).Should().NotContain("\\");
    }

    [Fact]
    public void O_pop_out_mostra_primeiro_os_atalhos_desta_tela_e_o_ir_para_com_os_setores()
    {
        var t = RenderComponent<ListaDeAtalhos>(p => p.Add(x => x.Aberto, true).Add(x => x.Grupos, MenuDoSistema.Grupos).Add(x => x.Caminho, "recepcao/pacientes"));
        t.FindAll("[data-atalhos]").Select(s => s.GetAttribute("data-atalhos")).Should().Equal("nesta-tela", "ir", "tela", "lista", "atendimento");
        t.Find("[data-atalhos=nesta-tela] h3").TextContent.Should().Be("Nesta tela");
        t.Find("[data-atalhos=nesta-tela]").TextContent.Should().Contain("Linha seguinte e anterior").And.Contain("Buscar na lista");
        t.FindAll("[data-atalho-do-setor]").Select(d => d.TextContent).Should().Equal("Consultório", "Financeiro");
        t.Find("[data-atalho-de=recepcao]").TextContent.Should().Be("Recepção do dia");
        t.Find("[data-atalhos=tela]").TextContent.Should().Contain("Ctrl").And.Contain("Esta lista").And.Contain("Esc");
        t.Markup.Should().NotContain("{", "sem chave solta na folha");

        // Em tela sem atalho próprio, a seção some; para quem só tem a Recepção, os setores não aparecem.
        IReadOnlyList<GrupoDoMenu> soRecepcao = [MenuDoSistema.Grupos.Single(g => g.Titulo == "Recepção")];
        var outra = RenderComponent<ListaDeAtalhos>(p => p.Add(x => x.Aberto, true).Add(x => x.Grupos, soRecepcao).Add(x => x.Caminho, "indicadores"));
        outra.FindAll("[data-atalhos=nesta-tela]").Should().BeEmpty();
        outra.FindAll("[data-atalho-do-setor]").Should().BeEmpty("prova negativa: quem não vê o setor não recebe o atalho dele");

        var fechada = RenderComponent<ListaDeAtalhos>(p => p.Add(x => x.Aberto, false).Add(x => x.Grupos, MenuDoSistema.Grupos));
        fechada.FindAll("[data-atalhos]").Should().BeEmpty("fechada, não desenha nada");
    }

    [Fact]
    public void A_moldura_poe_os_links_dos_setores_onde_o_G_e_a_letra_procura()
    {
        // O cdml.js clica em [data-menu-do-sistema] [data-atalho="G X"]: os links novos ficam dentro do trilho, fora do mapa do menu
        // (que os robôs e o AcessoPorPerfilTests leem inteiro).
        var m = RenderComponent<MainLayout>(p => p.Add(x => x.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<h1>Conteúdo</h1>"))));
        var links = m.FindAll("[data-menu-do-sistema] [data-atalhos-dos-setores] a");
        links.Select(a => a.GetAttribute("data-atalho")).Should().Equal("G C", "G F");
        links.Should().OnlyContain(a => a.GetAttribute("tabindex") == "-1");
        m.FindAll("[data-mapa-do-menu] [data-atalho-do-setor]").Should().BeEmpty();
        m.FindAll("[data-menu-do-sistema] [data-atalho='G C']").Should().ContainSingle("uma letra, um destino");
        m.FindAll("[data-menu-do-sistema] [data-atalho='G F']").Should().ContainSingle();
    }
}
