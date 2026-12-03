using Bunit;
using CDML.Dominio.Faturamento;
using CDML.Web.Moldura;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Configuracao.Convenios;

namespace CDML.Testes.Telas;

/// <summary>
/// v93 (dono, adendo B): a porta "Convênios" num lugar só, sobre a prévia (dados fictícios, hoje = 12/11/2026). Abas Painel,
/// Convênios, Preços (atalho para Serviços e preços), Autorizações, Guias, Lotes e Glosas; o convênio que não é operadora ANS
/// (o "Cartão Fictício Mais") mostra só Convênios e Preços.
/// </summary>
public class PortaDosConveniosTelaTests : ContextoDasTelas
{
    private Guid IdDe(string nome) => Services.GetRequiredService<FaturamentoDaPrevia>().Convenios.Single(c => c.Nome == nome).ConvenioId;

    private IRenderedComponent<Tela> Abrir(string endereco)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(endereco);
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-porta=convenios]").Count == 1);
        return t;
    }

    private static List<(string Rotulo, string Href)> Abas(IRenderedComponent<Tela> t) =>
        t.FindAll("[data-porta=convenios] a").Select(a => (a.TextContent.Trim(), a.GetAttribute("href") ?? string.Empty)).ToList();

    [Fact]
    public void A_lista_de_convenios_tem_a_porta_inteira_e_o_tipo_de_cada_um()
    {
        var t = Abrir("configuracao/convenios");
        Abas(t).Select(a => a.Rotulo).Should().Equal("Painel", "Convênios", "Preços", "Autorizações", "Guias", "Sem guia", "Lotes", "Glosas");
        Abas(t).Single(a => a.Rotulo == "Preços").Href.Should().Be("configuracao/servicos-e-precos", "sem convênio escolhido, a tela inteira");
        t.Find("[data-porta=convenios]").HasAttribute("data-porta-sem-tiss").Should().BeFalse();
        t.Markup.Should().NotContain("Convênios e preços", "o nome velho saiu");

        var tipos = t.FindAll("tbody tr[data-cartao-convenio]").Select(l => l.QuerySelector("[data-tipo-do-convenio]")!.TextContent.Trim()).ToList();
        tipos.Should().Contain("Operadora ANS (guia TISS)").And.Contain("Cartão de desconto · sem guia TISS");
        t.FindAll("tbody tr[data-cartao-convenio]").Single(l => l.TextContent.Contains("Cartão Fictício Mais", StringComparison.Ordinal))
            .QuerySelector("[data-tipo-do-convenio]")!.TextContent.Trim().Should().Be("Cartão de desconto · sem guia TISS");
    }

    [Fact]
    public void O_convenio_sem_ANS_mostra_so_Convenios_e_Precos_e_o_ANS_mostra_o_TISS()
    {
        var cartao = IdDe("Cartão Fictício Mais");
        var t = Abrir($"configuracao/convenios?convenio={cartao}");
        Abas(t).Should().Equal(("Convênios", $"configuracao/convenios?convenio={cartao}"), ("Preços", $"configuracao/servicos-e-precos?convenio={cartao}"));
        t.Find("[data-porta=convenios]").GetAttribute("data-porta-sem-tiss").Should().Be("true");

        // Prova negativa: a operadora ANS escolhida continua com as abas do TISS, e o Preços já filtrado por ela.
        var operadora = Services.GetRequiredService<FaturamentoDaPrevia>().Convenios.First(c => c.EhOperadoraAns && c.Situacao != SituacaoDoConvenio.Encerrado).ConvenioId;
        var u = Abrir($"configuracao/convenios?convenio={operadora}");
        Abas(u).Select(a => a.Rotulo).Should().Equal("Painel", "Convênios", "Preços", "Autorizações", "Guias", "Sem guia", "Lotes", "Glosas");
        Abas(u).Single(a => a.Rotulo == "Preços").Href.Should().Be($"configuracao/servicos-e-precos?convenio={operadora}");
        u.Find("[data-acao=precos-por-especialidade]").GetAttribute("href").Should().Be($"configuracao/servicos-e-precos?convenio={operadora}");
    }

    [Fact]
    public void Regras_da_porta_sem_TISS_e_do_menu_sem_convenio()
    {
        PortasDoFinanceiro.AbasDosConvenios().Select(v => v.Id).Should().Equal("painel", "convenios", "precos", "autorizacoes", "guias", "sem-guia", "lotes", "glosas");
        PortasDoFinanceiro.AbasDosConvenios(comTiss: false).Select(v => v.Id).Should().Equal("convenios", "precos");

        // Sem nenhum convênio ANS em uso (só cartão ou assistência, ou o ANS encerrado), a porta não tem TISS.
        PortasDoFinanceiro.TemTiss([(SituacaoDoConvenio.Ativo, false)]).Should().BeFalse();
        PortasDoFinanceiro.TemTiss([(SituacaoDoConvenio.Encerrado, true), (SituacaoDoConvenio.Ativo, false)]).Should().BeFalse();
        PortasDoFinanceiro.TemTiss([(SituacaoDoConvenio.Pausado, true)]).Should().BeTrue();

        // Sem convênio em uso, o menu perde o TISS, mas o item Convênios abre o cadastro (para criar o primeiro).
        PortasDoFinanceiro.EDoConvenio("configuracao/convenios").Should().BeFalse();
        PortasDoFinanceiro.EDoConvenio("faturamento/guias").Should().BeTrue();
        var sem = PortasDoFinanceiro.SemOsConvenios(MenuDoSistema.VisiveisPara(_ => true)).SelectMany(g => g.Itens).ToList();
        var item = sem.Single(i => i.Enderecos.Contains("configuracao/convenios"));
        item.Href.Should().Be("configuracao/convenios");
        item.Enderecos.Should().NotContain(e => e.StartsWith("faturamento", StringComparison.Ordinal));
        PortasDoFinanceiro.ServicosEPrecos.Contem("configuracao/convenios").Should().BeFalse("o cadastro dos convênios saiu de Serviços e preços");
    }
}
