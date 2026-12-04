using CDML.Dominio.Recursos;
using CDML.Web.Moldura;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v111, "O que há de novo": a regra pura (NovidadesDaVersao), em tabela. A lista sai do catálogo de recursos: só a versão atual,
/// só o que está ligado para a pessoa (e de que ele depende), só da área dela; "Ver agora" leva a uma tela que ela abre.
/// Cada teste diz a prova negativa: a linha da regra que, tirada, faz o teste cair.
/// </summary>
public class NovidadesDaVersaoTests
{
    private static readonly IReadOnlySet<string> Nada = new HashSet<string>();

    private static DefinicaoDeRecurso R(string chave, string area, string? novo = "v111", string? dependeDe = null, string[]? rotas = null, string onde = "Em algum lugar") =>
        new(chave, $"Nome de {chave}", $"Frase de {chave}.", area, onde, NovoDesde: novo, DependeDe: dependeDe, Rotas: rotas);

    private static List<GrupoDoMenu> Setores(params string[] titulos) => MenuDoSistema.Grupos.Where(g => titulos.Contains(g.Titulo)).ToList();

    private static IEnumerable<string> Chaves(IReadOnlyList<DefinicaoDeRecurso> catalogo, IReadOnlySet<string> desligados, IReadOnlyList<GrupoDoMenu> grupos, Func<string, bool>? podeAbrir = null) =>
        NovidadesDaVersao.Para(catalogo, desligados, grupos, podeAbrir ?? (_ => true)).Select(n => n.Chave);

    [Theory]
    [InlineData("v111", 111)]
    [InlineData("v98", 98)]
    [InlineData("V 7", 7)]
    [InlineData("v98-2", 98)]
    [InlineData("sem numero", null)]
    [InlineData(null, null)]
    public void O_numero_da_rodada(string? versao, int? esperado) => NovidadesDaVersao.Numero(versao).Should().Be(esperado);

    [Fact]
    public void A_versao_atual_e_a_de_maior_numero_e_nao_a_de_maior_texto()
    {
        // Prova negativa: comparando o texto, "v98" viria depois de "v111".
        NovidadesDaVersao.VersaoAtual([R("a", "Recepção", "v98"), R("b", "Recepção", "v111"), R("c", "Recepção", "v99"), R("d", "Recepção", null)]).Should().Be("v111");
        NovidadesDaVersao.VersaoAtual([R("d", "Recepção", null)]).Should().BeNull("catálogo sem rodada não tem novidade");
        NovidadesDaVersao.Numero(NovidadesDaVersao.VersaoAtual()).Should().BeGreaterThanOrEqualTo(111, "o catálogo de verdade tem os recursos da v111");
    }

    [Fact]
    public void So_entra_o_que_e_da_versao_atual()
    {
        var catalogo = new[] { R("velho", "Recepção", "v98"), R("antigo", "Recepção", null), R("novo", "Recepção") };
        Chaves(catalogo, Nada, Setores("Recepção")).Should().Equal("novo");
    }

    public static TheoryData<string[], string[]> PorArea => new()
    {
        { ["Recepção"], ["da-recepcao", "do-portal", "da-equipe"] },
        { ["Consultório"], ["do-consultorio", "da-equipe"] },
        { ["Financeiro"], ["do-financeiro", "da-equipe"] },
        { ["Convênios"], ["do-faturamento", "da-equipe"] },
        { ["Gestão"], ["da-gestao", "da-analise", "da-equipe"] },
        { ["Configuração"], ["da-configuracao", "da-equipe"] },
        { ["Recepção", "Financeiro"], ["da-recepcao", "do-portal", "do-financeiro", "da-equipe"] },
        { [], ["da-equipe"] },
    };

    [Theory]
    [MemberData(nameof(PorArea))]
    public void Cada_pessoa_ve_so_as_novidades_dos_setores_que_tem_no_menu(string[] setores, string[] esperadas)
    {
        // Prova negativa: sem o filtro do setor (SetorDaArea + grupos), a recepção veria a novidade do financeiro.
        var catalogo = new[]
        {
            R("da-recepcao", "Recepção"), R("do-portal", "Portal"), R("do-consultorio", "Consultório"), R("do-financeiro", "Financeiro"), R("do-faturamento", "Faturamento"),
            R("da-gestao", "Gestão"), R("da-analise", "Análise"), R("da-configuracao", "Configuração"), R("da-equipe", "Equipe"),
        };
        Chaves(catalogo, Nada, Setores(setores)).Should().BeEquivalentTo(esperadas);
    }

    [Fact]
    public void Recurso_desligado_para_a_pessoa_nao_aparece_nem_o_que_depende_dele()
    {
        var catalogo = new[] { R("pai", "Recepção"), R("filho", "Recepção", dependeDe: "pai"), R("neto", "Recepção", dependeDe: "filho"), R("outro", "Recepção") };
        Chaves(catalogo, Nada, Setores("Recepção")).Should().Equal("pai", "filho", "neto", "outro");
        Chaves(catalogo, new HashSet<string> { "outro" }, Setores("Recepção")).Should().Equal("pai", "filho", "neto");
        // Prova negativa: sem andar pela cadeia do DependeDe, "filho" e "neto" continuariam na lista com o pai desligado.
        Chaves(catalogo, new HashSet<string> { "pai" }, Setores("Recepção")).Should().Equal("outro");
    }

    [Fact]
    public void Com_o_proprio_recurso_desligado_nao_ha_lista_e_ele_nunca_se_anuncia()
    {
        var catalogo = new[] { R(RecursosDaGestaoV111.OQueHaDeNovo, "Equipe"), R("novo", "Recepção") };
        Chaves(catalogo, Nada, Setores("Recepção")).Should().Equal("novo");
        Chaves(catalogo, new HashSet<string> { RecursosDaGestaoV111.OQueHaDeNovo }, Setores("Recepção")).Should().BeEmpty("prova negativa: sem a trava do recurso, a lista seguiria aparecendo");
    }

    [Fact]
    public void Recurso_com_rota_e_de_quem_abre_a_tela_e_o_ver_agora_leva_a_ela()
    {
        var catalogo = new[] { R("com-rota", "Financeiro", rotas: ["/fechada", "aberta/aqui"]) };
        // Quem abre a segunda rota vê, mesmo sem o setor no menu; o destino é a primeira rota que ELA abre.
        NovidadesDaVersao.Para(catalogo, Nada, Setores("Recepção"), e => e == "aberta/aqui").Should().ContainSingle().Which.Destino.Should().Be("aberta/aqui");
        // Prova negativa: quem tem o setor mas não abre nenhuma rota não vê (a permissão da tela manda).
        Chaves(catalogo, Nada, Setores("Financeiro"), _ => false).Should().BeEmpty();
    }

    [Fact]
    public void Sem_rota_o_ver_agora_leva_a_tela_citada_no_onde_ou_a_entrada_do_setor()
    {
        var recepcao = Setores("Recepção");
        var catalogo = new[]
        {
            R("na-visao", "Recepção", onde: "Recepção › Pacientes para voltar › Sugeridos"),
            R("na-funcao", "Recepção", onde: "Recepção › Pacientes › Ficha"),
            R("no-setor", "Recepção"),
            R("de-todos", "Equipe", onde: "Tecla ? em qualquer tela"),
        };
        var lista = NovidadesDaVersao.Para(catalogo, Nada, recepcao, _ => true).ToDictionary(n => n.Chave, n => n.Destino);
        lista["na-visao"].Should().Be("recepcao/retencao", "a visão da porta com esse nome");
        lista["na-funcao"].Should().Be("recepcao/pacientes", "a função do menu com esse nome");
        lista["no-setor"].Should().Be(MenuDoSistema.Entrada(recepcao[0]).Href, "sem tela citada, a entrada do setor");
        lista["de-todos"].Should().BeNull("sem tela para abrir, sem botão");
        // A tela citada que a pessoa NÃO abre: a novidade não é dela (não aparece, nem com a entrada do setor no lugar).
        var semRetencao = NovidadesDaVersao.Para(catalogo, Nada, recepcao, e => e != "recepcao/retencao");
        semRetencao.Select(n => n.Chave).Should().NotContain("na-visao").And.Contain(["na-funcao", "no-setor", "de-todos"]);
        // O mesmo para a área de todos: citou uma tela que a pessoa não abre, não aparece.
        var deTodosComTela = new[] { R("de-todos-na-visao", "Equipe", onde: "Recepção › Pacientes para voltar") };
        NovidadesDaVersao.Para(deTodosComTela, Nada, recepcao, e => e != "recepcao/retencao").Should().BeEmpty();
        NovidadesDaVersao.Para(deTodosComTela, Nada, recepcao, _ => true).Single().Destino.Should().Be("recepcao/retencao");
    }

    [Fact]
    public void O_recurso_que_outra_area_registrar_na_versao_atual_aparece_sozinho()
    {
        var atual = NovidadesDaVersao.VersaoAtual()!;
        IReadOnlyList<DefinicaoDeRecurso> juntado = [.. CatalogoDeRecursos.Todos, R("de-outro-ramo", "Consultório", atual)];
        var doMaster = Chaves(juntado, Nada, MenuDoSistema.Grupos).ToList();
        doMaster.Should().Contain("de-outro-ramo");
        // Quem vê tudo e abre tudo recebe todo recurso da versão atual, menos o próprio aviso.
        doMaster.Should().BeEquivalentTo(juntado.Where(d => d.NovoDesde == atual && d.Chave != RecursosDaGestaoV111.OQueHaDeNovo).Select(d => d.Chave));
        Chaves(juntado, Nada, Setores("Recepção"), _ => false).Should().NotContain("de-outro-ramo", "é do consultório");
    }

    [Fact]
    public void Todo_recurso_da_versao_atual_tem_area_que_a_regra_conhece_e_frase_curta()
    {
        var atual = NovidadesDaVersao.VersaoAtual()!;
        foreach (var d in CatalogoDeRecursos.Todos.Where(d => d.NovoDesde == atual))
        {
            (d.Area == "Equipe" || NovidadesDaVersao.SetorDaArea(d.Area) is not null || d.Rotas is { Count: > 0 })
                .Should().BeTrue($"o recurso {d.Chave} (área {d.Area}) precisa cair num setor do menu para alguém ver a novidade");
            d.Descricao.Should().NotContain("{", $"sem chave solta na frase de {d.Chave}");
        }
    }
}
