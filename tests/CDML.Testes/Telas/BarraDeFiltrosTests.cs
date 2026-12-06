using Bunit;
using Bunit.TestDoubles;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// A barra de filtros (docs/design-system/filtros.md): pílulas, "Mais filtros", chips com ×, "Limpar filtros", a contagem
/// "12 de 33", o endereço como memória (com replace) e o vazio próprio do filtro. Depois, nas telas da recepção (prévia, hoje
/// 12/11/2026): a agenda diz o que o filtro esconde e os pacientes filtram pelo endereço. Dados inventados.
/// </summary>
public class BarraDeFiltrosTests : ContextoDasTelas
{
    private FakeNavigationManager Nav => Services.GetRequiredService<FakeNavigationManager>();

    private static readonly IReadOnlyList<DefinicaoDeFiltro> Definicoes =
    [
        new("profissional", "Profissional", [new("p1", "Dra. Exemplo Um"), new("p2", "Psic. Exemplo Dois")], Principal: true),
        new("situacao", "Situação", [new("Agendado", "Agendado"), new("Faltou", "Faltou")], Principal: true),
        new("convenio", "Convênio", [new("particular", "Particular"), new("c1", "Convênio Fictício A")]),
        DefinicaoDeFiltro.Marca("encaixe", "Só encaixes"),
    ];

    private sealed class Mudancas
    {
        public List<EstadoDosFiltros> Estados { get; } = [];
    }

    private IRenderedComponent<BarraDeFiltros> Barra(EstadoDosFiltros estado, Mudancas mudancas, int? encontrados = 12, int? total = 33)
    {
        IRenderedComponent<BarraDeFiltros>? barra = null;
        barra = RenderComponent<BarraDeFiltros>(p => p
            .Add(b => b.Id, "tb")
            .Add(b => b.Rotulo, "Filtros de teste")
            .Add(b => b.RotuloDaBusca, "Paciente")
            .Add(b => b.Definicoes, Definicoes)
            .Add(b => b.Estado, estado)
            .Add(b => b.Encontrados, encontrados)
            .Add(b => b.Total, total)
            .Add(b => b.Unidade, "horários")
            .Add(b => b.UnidadeNoSingular, "horário")
            .Add(b => b.EstadoChanged, e =>
            {
                mudancas.Estados.Add(e);
                barra!.SetParametersAndRender(q => q.Add(b => b.Estado, e));
            }));
        return barra;
    }

    [Fact]
    public void Linha_tem_busca_pilulas_principais_mais_filtros_e_a_contagem_que_o_filtro_deixou()
    {
        var t = Barra(EstadoDosFiltros.Nenhum, new Mudancas());
        t.Find("[data-barra-filtros]").GetAttribute("role").Should().Be("search");
        t.Find("[data-barra-filtros]").GetAttribute("aria-label").Should().Be("Filtros de teste");
        t.Find("#tb-busca").GetAttribute("placeholder").Should().Be("Paciente");
        t.FindAll("[data-filtro]").Select(f => f.GetAttribute("data-filtro")).Should().Equal("profissional", "situacao");
        t.Find("#filtro-tb-profissional").GetAttribute("aria-label").Should().Be("Profissional: todos");
        t.Find("[data-acao=mais-filtros]").TextContent.Should().Be("Mais filtros", "sem filtro escondido, sem número");
        t.Find("[data-contagem]").TextContent.Should().Be("12 de 33 horários");
        t.Find("[data-contagem]").GetAttribute("role").Should().Be("status", "o leitor de tela ouve a contagem mudar");
        t.FindAll("[data-chips]").Should().BeEmpty("sem filtro, sem fila de chips");
    }

    [Fact]
    public void Contagem_sem_filtro_diz_so_o_total_e_no_singular_quando_e_um()
    {
        Barra(EstadoDosFiltros.Nenhum, new Mudancas(), 33, 33).Find("[data-contagem]").TextContent.Should().Be("33 horários");
        Barra(EstadoDosFiltros.Nenhum, new Mudancas(), 1, 1).Find("[data-contagem]").TextContent.Should().Be("1 horário");
        Barra(EstadoDosFiltros.Nenhum, new Mudancas(), null, null).FindAll("[data-contagem]").Should().BeEmpty("carregando, a contagem não aparece");
    }

    [Fact]
    public void Pilula_de_varios_marca_e_desmarca_sem_fechar_e_volta_ao_endereco_com_replace()
    {
        Nav.NavigateTo("recepcao/agenda?dia=2026-11-12");
        var mudancas = new Mudancas();
        var t = Barra(EstadoDosFiltros.Nenhum, mudancas);
        NaFila(t, () => t.Find("#filtro-tb-profissional").Click());
        NaFila(t, () => t.Find("#filtro-tb-profissional-op-0").Click());
        NaFila(t, () => t.Find("#filtro-tb-profissional-op-1").Click());
        t.FindAll("[id^=filtro-tb-profissional-op-]").Should().HaveCount(2, "com vários, o menu fica aberto para marcar mais");
        t.Find("#filtro-tb-profissional-op-0").GetAttribute("aria-selected").Should().Be("true");
        t.Find("[role=listbox]").GetAttribute("aria-multiselectable").Should().Be("true");
        mudancas.Estados.Last().De("profissional").Should().Equal("p1", "p2");
        t.Find("#filtro-tb-profissional").TextContent.Should().Be("Profissional · 2");
        Nav.Uri.Should().Contain("dia=2026-11-12", "o que não é filtro fica no endereço").And.Contain("profissional=p1%2Cp2");
        Nav.History.First().Options.ReplaceHistoryEntry.Should().BeTrue("trocar o filtro não empilha o histórico");

        NaFila(t, () => t.Find("[data-menu-fora]").Click());
        t.FindAll("[id^=filtro-tb-profissional-op-]").Should().BeEmpty("clique fora fecha");
    }

    [Fact]
    public void Chips_um_por_valor_com_o_x_e_limpar_tira_tudo()
    {
        Nav.NavigateTo("recepcao/agenda?profissional=p1,p2&encaixe=sim#busca=ana");
        var mudancas = new Mudancas();
        var estado = EstadoDosFiltros.DoEndereco(Nav.Uri, Definicoes);
        var t = Barra(estado, mudancas);
        t.FindAll("[data-chip-filtro]").Select(c => c.TextContent.Trim()).Should().Equal("“ana”", "Profissional: Dra. Exemplo Um", "Profissional: Psic. Exemplo Dois", "Só encaixes");
        t.FindAll("[data-chip-filtro]")[1].GetAttribute("aria-label").Should().Be("Tirar o filtro Profissional: Dra. Exemplo Um");
        t.Find("[data-acao=mais-filtros]").TextContent.Should().Contain("1", "o encaixe mora em Mais filtros e conta ali");

        NaFila(t, () => t.FindAll("[data-chip-filtro=profissional]")[0].Click());
        mudancas.Estados.Last().De("profissional").Should().Equal("p2");
        Nav.Uri.Should().Contain("profissional=p2").And.Contain("encaixe=sim");

        NaFila(t, () => t.Find("[data-acao=limpar-filtros]").Click());
        mudancas.Estados.Last().Vazio.Should().BeTrue();
        Nav.Uri.Should().EndWith("recepcao/agenda", "sem filtro, o endereço fica limpo");
        t.FindAll("[data-chips]").Should().BeEmpty();
    }

    [Fact]
    public void Mais_filtros_abre_um_dialogo_com_campos_de_marcar_e_fecha_no_pronto()
    {
        var mudancas = new Mudancas();
        var t = Barra(EstadoDosFiltros.Nenhum, mudancas);
        NaFila(t, () => t.Find("[data-acao=mais-filtros]").Click());
        t.Find("[data-acao=mais-filtros]").GetAttribute("aria-expanded").Should().Be("true");
        var dialogo = t.Find("[data-mais-filtros]");
        dialogo.GetAttribute("role").Should().Be("dialog");
        dialogo.QuerySelector("fieldset legend")!.TextContent.Should().Be("Convênio");
        dialogo.QuerySelectorAll("fieldset input[type=checkbox]").Should().HaveCount(2);

        NaFila(t, () => t.FindAll("[data-mais-filtros] fieldset input")[0].Change(true));
        NaFila(t, () => t.Find("[data-mais-filtros] input[data-filtro-marca=encaixe]").Change(true));
        mudancas.Estados.Last().De("convenio").Should().Equal("particular");
        mudancas.Estados.Last().Ligada("encaixe").Should().BeTrue();
        t.Find("[data-acao=mais-filtros]").TextContent.Should().Contain("2");

        NaFila(t, () => t.Find("[data-acao=pronto]").Click());
        t.FindAll("[data-mais-filtros]").Should().BeEmpty();
    }

    [Fact]
    public void Endereco_ignora_valor_fora_das_opcoes_e_guarda_so_um_no_filtro_de_um()
    {
        IReadOnlyList<DefinicaoDeFiltro> defs = [.. Definicoes, new("prazo", "Prazo", [new("Hoje", "Hoje"), new("Atrasado", "Atrasado")], Varios: false)];
        var e = EstadoDosFiltros.DoEndereco("http://localhost/x?profissional=p1,zzz&situacao=&prazo=Hoje,Atrasado&encaixe=talvez&outra=1", defs);
        e.De("profissional").Should().Equal("p1");
        e.De("situacao").Should().BeEmpty();
        e.De("prazo").Should().Equal("Hoje");
        e.Ligada("encaixe").Should().BeFalse();
        e.Valores.Keys.Should().NotContain("outra", "o que não é filtro não entra no estado");
        e.Quantos.Should().Be(2);
        e.Com("profissional", ["p1"]).ApenasDe([Definicoes[1]]).Vazio.Should().BeTrue("trocar de aba tira o filtro que a nova aba não mostra");
    }

    [Fact]
    public void Vazio_do_filtro_tem_a_sua_frase_e_uma_saida_so()
    {
        var limpou = false;
        var t = RenderComponent<VazioDoFiltro>(p => p.Add(v => v.Texto, "Há 33 horários neste dia, mas nenhum com estes filtros.").Add(v => v.OnLimpar, () => limpou = true));
        t.Find("[data-vazio-do-filtro] h2").TextContent.Should().Be("Nenhum resultado com estes filtros");
        t.Find("[data-vazio-do-filtro] p").TextContent.Should().Contain("33 horários");
        t.FindAll("button").Should().ContainSingle().Which.TextContent.Should().Be("Limpar filtros");
        t.Find("button").Click();
        limpou.Should().BeTrue();
    }

    // ───── Nas telas ─────

    [Fact]
    public async Task Agenda_filtrada_pelo_endereco_mostra_uma_coluna_e_diz_o_que_escondeu()
    {
        var profissionais = await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync();
        var livia = profissionais.Single(p => p.Nome == "Dra. Lívia Moraes");
        Nav.NavigateTo($"recepcao/agenda?profissional={livia.ProfissionalId}");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll(".grade-agenda__col").Count > 0 && t.FindAll("[data-contagem]").Count == 1);
        t.FindAll(".grade-agenda__cab .grade-agenda__nome").Select(c => c.TextContent).Should().Equal("Dra. Lívia Moraes");
        t.Find("[data-filtro-esconde]").TextContent.Should().Contain($"O filtro esconde {profissionais.Count - 1} profissionais");
        t.Find("[data-chip-filtro=profissional]").TextContent.Should().Contain("Profissional: Dra. Lívia Moraes");
        t.Find("[data-contagem]").TextContent.Should().MatchRegex("^[0-9]+ de [0-9]+ horários$");

        NaFila(t, () => t.Find("[data-acao=limpar-filtros]").Click());
        Esperar(t, () => t.FindAll(".grade-agenda__cab .grade-agenda__nome").Count == profissionais.Count);
        t.FindAll("[data-filtro-esconde]").Should().BeEmpty();
        Nav.Uri.Should().NotContain("profissional=");
    }

    [Fact]
    public void Lista_de_espera_sem_ninguem_no_filtro_mostra_o_vazio_do_filtro()
    {
        Nav.NavigateTo("recepcao/agenda?visao=espera&prioridade=Urgente#busca=ninguem-com-este-nome");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll("[data-vazio-do-filtro]").Count == 1);
        t.Find("[data-vazio-do-filtro]").TextContent.Should().Contain("nenhum com estes filtros");
        NaFila(t, () => t.Find("[data-acao=limpar-filtros-vazio]").Click());
        Esperar(t, () => t.FindAll("[data-vazio-do-filtro]").Count == 0 && t.FindAll("tr[data-linha]").Count > 0);
    }

    [Fact]
    public void Pacientes_filtram_pelo_endereco_e_a_contagem_vem_da_consulta()
    {
        Nav.NavigateTo("recepcao/pacientes?incompleto=sim");
        var t = RenderComponent<Pacientes>();
        Esperar(t, () => t.FindAll("[data-contagem]").Count == 1 && (t.FindAll("tr[data-linha]").Count > 0 || t.FindAll("[data-vazio-do-filtro]").Count > 0));
        t.Find("[data-chip-filtro=incompleto]").TextContent.Should().Contain("Cadastro incompleto");
        var contagem = t.Find("[data-contagem]").TextContent;
        contagem.Should().MatchRegex("^[0-9]+ de [0-9]+ pacientes$|^[0-9]+ pacientes?$");
    }

    [Fact]
    public void Pacientes_paginados_no_banco_filtram_e_voltam_a_pagina_1_com_o_total_do_filtro()
    {
        Nav.NavigateTo("recepcao/pacientes?pagina=2");
        var t = RenderComponent<Pacientes>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0 && t.FindAll(".paginacao [aria-current=page]").Count == 1);
        t.Find(".paginacao [aria-current=page]").TextContent.Should().Be("2", "a página do endereço vale na entrada");
        var cadastro = TotalDaLista(t);
        t.Find("[data-contagem]").TextContent.Should().Be($"{cadastro} pacientes", "sem filtro, o cadastro inteiro");

        NaFila(t, () => t.Find("[data-acao=mais-filtros]").Click());
        NaFila(t, () => t.Find("[data-mais-filtros] [data-filtro-marca=sem-whatsapp]").Change(true));
        Esperar(t, () => t.FindAll("[data-chip-filtro=sem-whatsapp]").Count == 1 && t.Find("[data-contagem]").TextContent.Contains(" de ", StringComparison.Ordinal));

        var filtrados = TotalDaLista(t);
        filtrados.Should().BeLessThan(cadastro);
        t.Find("[data-contagem]").TextContent.Should().Be($"{filtrados} de {cadastro} pacientes", "a contagem é do filtro inteiro, não da página");
        t.Find("[data-numero=pacientes] [data-conta]").TextContent.Should().Be(filtrados.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (t.FindAll(".paginacao [aria-current=page]").Count == 1) t.Find(".paginacao [aria-current=page]").TextContent.Should().Be("1", "filtrar volta à página 1");
        Nav.Uri.Should().Contain("sem-whatsapp=sim").And.NotContain("pagina=");
        DeTodasAsPaginas(t, x => x.FindAll("tr[data-linha]").Select(l => l.GetAttribute("data-linha"))).Should().HaveCount(filtrados).And.OnlyHaveUniqueItems();
    }
}
