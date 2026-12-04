using CDML.Dominio.Recursos;
using CDML.Web.Moldura;
using FluentAssertions;

namespace CDML.Testes.Recursos;

/// <summary>
/// Recursos cobrindo todo o sistema (pedido do dono, 21/11): cada tela/feature tem um recurso, agrupado por área, ligado por
/// padrão; desligar esconde (menu, Ctrl K, barra de baixo e rota), nunca abre acesso. A tela Recursos e a de acessos ficam de
/// fora de propósito, para não dar para esconder os controles que religam nem trancar a administração.
/// </summary>
public class RecursosTodoOSistemaTests
{
    // Não desligáveis de propósito: a landing (""), a própria tela Recursos e a administração de acessos.
    private static readonly HashSet<string> ForaDeProposito = new(StringComparer.Ordinal) { "", "acessos", "configuracao/recursos" };

    [Fact]
    public void Todo_item_de_menu_que_abre_tela_tem_um_recurso_menos_os_de_proposito_de_fora()
    {
        foreach (var item in MenuDoSistema.Todos.Where(i => !i.Fase2 && !ForaDeProposito.Contains(i.Href)))
        {
            RotasDosRecursos.ChaveDa(item.Href).Should().NotBeNull($"a tela \"{item.Rotulo}\" ({item.Href}) deve poder ser ligada/desligada");
        }
    }

    [Fact]
    public void A_tela_Recursos_e_a_de_acessos_nunca_sao_desligaveis()
    {
        RotasDosRecursos.ChaveDa("configuracao/recursos").Should().BeNull("não se pode esconder os próprios controles");
        RotasDosRecursos.ChaveDa("acessos").Should().BeNull("não se pode esconder a administração de acessos");
    }

    [Fact]
    public void Toda_rota_mapeada_aponta_para_um_recurso_do_catalogo_e_tudo_nasce_ligado()
    {
        var chaves = CatalogoDeRecursos.Todos.Select(r => r.Chave).ToHashSet(StringComparer.Ordinal);
        RotasDosRecursos.Rotas.Select(r => r.Chave).Should().OnlyContain(c => chaves.Contains(c), "nenhuma rota aponta para um recurso que não existe");
        CatalogoDeRecursos.Todos.Where(r => !r.LigadoPorPadrao && r.NovoDesde is null).Select(r => r.Chave).Should().Equal([CatalogoDeRecursos.Orcamentos],
            "tudo ligado, menos Orçamentos (v89) e os pilotos, que trazem a rodada");
        CatalogoDeRecursos.Todos.Select(r => r.Chave).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Desligar_um_recurso_tira_so_a_tela_dele_do_menu()
    {
        var menu = RotasDosRecursos.SemDesligados(MenuDoSistema.Grupos, new HashSet<string>(StringComparer.Ordinal) { CatalogoDeRecursos.Agenda });
        var hrefs = menu.SelectMany(g => g.Itens).Select(i => i.Href).ToList();
        hrefs.Should().NotContain("recepcao/agenda", "a Agenda desligada some");
        hrefs.Should().Contain("recepcao/pacientes").And.Contain("recepcao", "o resto da Recepção fica");
    }

    [Fact]
    public void A_rota_mais_especifica_vence_desligar_o_painel_nao_tira_as_guias()
    {
        RotasDosRecursos.ChaveDa("faturamento").Should().Be(CatalogoDeRecursos.PainelDoFaturamento);
        RotasDosRecursos.ChaveDa("faturamento/guias").Should().Be(CatalogoDeRecursos.Guias);
        var menu = RotasDosRecursos.SemDesligados(MenuDoSistema.Grupos, new HashSet<string>(StringComparer.Ordinal) { CatalogoDeRecursos.PainelDoFaturamento });
        var hrefs = menu.SelectMany(g => g.Itens).Select(i => i.Href).ToList();
        hrefs.Should().NotContain("faturamento").And.Contain("configuracao/convenios", "v88: a porta Convênios leva à próxima visão ligada (v93: o cadastro, a 2ª aba)");
    }

    [Fact]
    public void Desligar_a_area_inteira_some_o_modulo_do_menu()
    {
        var doFaturamento = CatalogoDeRecursos.Todos.Where(r => r.Area == "Faturamento").Select(r => r.Chave).ToHashSet(StringComparer.Ordinal);
        doFaturamento.Should().NotBeEmpty();
        var menu = RotasDosRecursos.SemDesligados(MenuDoSistema.Grupos, doFaturamento);
        // v93 (adendo B): o cadastro dos convênios é da Configuração e serve também ao cartão sem ANS (que não fatura guia).
        // Com o Faturamento desligado, o setor Convênios fica só com ele: nenhum endereço do TISS no menu.
        var convenios = menu.Single(g => g.Titulo == "Convênios").Itens.Should().ContainSingle().Subject;
        convenios.Href.Should().Be("configuracao/convenios");
        convenios.Enderecos.Where(e => RotasDosRecursos.ChaveDa(e) is { } c && doFaturamento.Contains(c)).Should().NotContain(convenios.Href);
    }

    [Fact]
    public void O_Ctrl_K_e_a_barra_herdam_pela_mesma_rota_a_acao_cai_na_tela()
    {
        // As ações do Ctrl K são a mesma rota da tela (sem a consulta): a flag da tela cobre a ação.
        RotasDosRecursos.ChaveDa("pagar?acao=lancar").Should().Be(CatalogoDeRecursos.ContasAPagar);
        RotasDosRecursos.ChaveDa("caixa?acao=abrir").Should().Be(CatalogoDeRecursos.CaixaDoDia);
        RotasDosRecursos.ChaveDa("configuracao/cadastros?aba=contrapartes&acao=nova").Should().Be(CatalogoDeRecursos.Cadastros);
    }
}
