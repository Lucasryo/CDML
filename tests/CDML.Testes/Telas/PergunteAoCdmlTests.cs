using Bunit;
using Bunit.TestDoubles;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v111 "Pergunte ao CDML" no Ctrl K, sobre a prévia (o motor de verdade com dados fictícios; hoje é quinta, 12/11/2026): as
/// perguntas prontas do perfil, o cartão com o número, como foi entendido e o botão da tela filtrada, o "não era isso", a escolha
/// quando o nome casa com mais de um, o teclado e as duas portas (permissão e recurso desligado).
/// </summary>
public class PergunteAoCdmlTests : ContextoDasTelas
{
    private IRenderedComponent<Comando> Abrir()
    {
        var c = RenderComponent<Comando>(p => p.Add(x => x.Aberto, true));
        return c;
    }

    private static void Digitar(IRenderedComponent<Comando> c, string frase) => NaFila(c, () => c.Find(".comando__busca input").Input(frase));

    private static void EsperarResposta(IRenderedComponent<Comando> c, string intencao) =>
        Esperar(c, () => c.FindAll($"[data-resposta-do-comando={intencao}]").Count == 1 && c.FindAll("[data-respondendo]").Count == 0);

    [Fact]
    public void Aberto_traz_as_perguntas_prontas_e_a_primeira_responde_com_o_numero_e_o_botao_da_tela()
    {
        var c = Abrir();
        Esperar(c, () => c.FindAll("[data-comando-item=Pergunte]").Count > 0);
        var prontas = c.FindAll("[data-comando-item=Pergunte]");
        prontas.Count.Should().BeInRange(3, 5);
        prontas.Should().OnlyContain(p => p.NodeName == "BUTTON", "a pergunta pronta não leva a tela: ela pergunta");
        prontas[0].TextContent.Should().Be("quanto recebi hoje");

        NaFila(c, () => c.FindAll("[data-comando-item=Pergunte]")[0].Click());
        EsperarResposta(c, "QuantoRecebi");
        c.Find(".comando__busca input").GetAttribute("value").Should().Be("quanto recebi hoje", "a pergunta fica no campo, para a pessoa mudar");
        c.Find("[data-entendido]").TextContent.Should().Be("Recebido no balcão · hoje, 12/11");
        c.Find("[data-resposta-valor]").TextContent.Should().StartWith("R$").And.MatchRegex(@"\d,\d\d$");
        var botao = c.FindAll("[data-comando-item=Resposta]").Should().ContainSingle().Subject;
        (botao.NodeName, botao.GetAttribute("href"), botao.GetAttribute("aria-selected")).Should().Be(("A", "recepcao/caixa?dia=2026-11-12", "true"), "Enter leva à tela já no dia");
        botao.TextContent.Should().Be("Abrir Entradas e saídas de 12/11");
        c.FindAll("[data-comando-vazio]").Should().BeEmpty("com resposta, nada de 'Nada encontrado'");
        c.FindAll("[data-comando-item=Pergunte]").Should().BeEmpty("digitando, as prontas saem");
        c.Find("[data-resposta-do-comando] [role=status]").TextContent.Should().StartWith("Recebido no balcão, hoje, 12/11: R$", "o leitor de tela ouve a resposta");
        c.Markup.Should().NotContainAny("✨", "{", "IA ", "inteligência artificial");
    }

    [Fact]
    public void Nao_era_isso_troca_o_periodo_no_lugar_e_o_Enter_abre_a_tela_filtrada()
    {
        var c = Abrir();
        Digitar(c, "Quem faltou hoje?");
        EsperarResposta(c, "QuemFaltou");
        c.Find("[data-entendido]").TextContent.Should().Be("Faltas · hoje, 12/11");
        c.Find("[data-corrigir-periodo=hoje]").GetAttribute("aria-pressed").Should().Be("true");
        c.FindAll("[data-corrigir-periodo]").Select(b => b.TextContent).Should().Equal("Hoje", "Ontem", "Essa semana", "Este mês");

        // Enter num botão de troca troca o período: não pode abrir a tela (a tecla sobe até a caixa do Ctrl K).
        var ontem = c.Find("[data-corrigir-periodo=ontem]");
        NaFila(c, () => { ontem.KeyDown(new KeyboardEventArgs { Key = "Enter" }); c.Find("[data-corrigir-periodo=ontem]").Click(); });
        Esperar(c, () => c.Find("[data-entendido]").TextContent == "Faltas · ontem, 11/11");
        Services.GetRequiredService<FakeNavigationManager>().Uri.Should().NotContain("recepcao", "o Enter no botão de troca não navega");
        c.Find("[data-corrigir-periodo=ontem]").GetAttribute("aria-pressed").Should().Be("true");
        c.Find("[data-comando-item=Resposta]").GetAttribute("href").Should().Be("recepcao?dia=2026-11-11");

        NaFila(c, () => c.Find(".comando").KeyDown(new KeyboardEventArgs { Key = "Enter" }));
        Services.GetRequiredService<FakeNavigationManager>().Uri.Should().EndWith("recepcao?dia=2026-11-11");
    }

    [Fact]
    public void Nome_que_casa_com_mais_de_um_pergunta_qual_e_a_escolha_responde()
    {
        var c = Abrir();
        Digitar(c, "abrir ficha de fict");
        EsperarResposta(c, "AbrirFicha");
        c.Find("[data-resposta-pergunta]").TextContent.Should().Be("Qual paciente?");
        var escolhas = c.FindAll("[data-comando-item=Resposta]");
        escolhas.Count.Should().BeGreaterThan(1);
        escolhas.Should().OnlyContain(e => e.NodeName == "BUTTON");
        var nome = escolhas[1].QuerySelector("span")!.TextContent;

        NaFila(c, () => c.Find(".comando").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" }));
        c.FindAll("[data-comando-item=Resposta]")[1].GetAttribute("aria-selected").Should().Be("true");
        NaFila(c, () => c.Find(".comando").KeyDown(new KeyboardEventArgs { Key = "Enter" }));
        Esperar(c, () => c.FindAll("[data-resposta-pergunta]").Count == 0 && c.FindAll("[data-comando-item=Resposta]").Count == 1);
        var ficha = c.Find("[data-comando-item=Resposta]");
        ficha.TextContent.Should().Be($"Abrir a ficha de {nome}");
        ficha.GetAttribute("href").Should().StartWith("recepcao/pacientes?paciente=");
    }

    [Fact]
    public void Frase_que_nao_e_pergunta_segue_na_busca_normal()
    {
        var c = Abrir();
        Digitar(c, "receita");
        c.FindAll("[data-resposta-do-comando]").Should().BeEmpty();
        c.FindAll("[data-comando-item='Ir para']").Should().Contain(i => i.GetAttribute("href") == "consultorio/documentos");
        Digitar(c, "quanto custa a consulta");
        c.FindAll("[data-resposta-do-comando]").Should().BeEmpty("não inventa resposta");
        Esperar(c, () => c.FindAll("[data-comando-vazio]").Count == 1); // a busca de pacientes espera a digitação parar (v115)
    }

    [Fact]
    public void Quem_so_atende_nao_ve_dinheiro_nem_recebe_pergunta_pronta_dele_mas_pede_o_documento()
    {
        VerComoProfissional();
        var c = Abrir();
        Esperar(c, () => c.FindAll("[data-comando-item='Ir para']").Count > 0);
        c.FindAll("[data-comando-item=Pergunte]").Select(p => p.TextContent).Should().NotContain(p => p.Contains("receb", StringComparison.Ordinal), "sem acesso, nem sugere");

        Digitar(c, "quanto recebi hoje");
        Esperar(c, () => c.FindAll("[data-respondendo]").Count == 0 && c.FindAll("[data-comando-vazio]").Count == 1);
        c.FindAll("[data-resposta-do-comando]").Should().BeEmpty("sem a permissão do dado, não responde");
        Digitar(c, "quanto falta receber este mês");
        Esperar(c, () => c.FindAll("[data-respondendo]").Count == 0 && c.FindAll("[data-comando-vazio]").Count == 1);
        c.FindAll("[data-resposta-do-comando]").Should().BeEmpty();

        Digitar(c, "atestado para bento arruda");
        EsperarResposta(c, "Documento");
        c.Find("[data-entendido]").TextContent.Should().Be("Atestado · Bento Arruda Lins");
        c.Find("[data-comando-item=Resposta]").GetAttribute("href").Should().StartWith("consultorio/documentos?paciente=");
    }

    [Fact]
    public async Task Com_o_recurso_desligado_nao_ha_pergunta_pronta_nem_resposta()
    {
        var recursos = Services.GetRequiredService<CDML.Web.Previa.RecepcaoDaPrevia>().Recursos(Services);
        var r = await recursos.MudarAsync(new MudancaPedida(RecursosDoDesign.PergunteAoCdml, EscopoDoRecurso.Ambiente, "Production", false, "teste do recurso desligado"));
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var c = Abrir();
        Esperar(c, () => c.FindAll("[data-comando-item='Ir para']").Count > 0);
        Digitar(c, "quem faltou hoje");
        Esperar(c, () => c.FindAll("[data-respondendo]").Count == 0 && c.FindAll("[data-comando-vazio]").Count == 1);
        c.FindAll("[data-resposta-do-comando]").Should().BeEmpty("desligado em O que a clínica usa, o Ctrl K volta a ser só a busca");
        Digitar(c, string.Empty);
        c.FindAll("[data-comando-item=Pergunte]").Should().BeEmpty();
        CatalogoDeRecursos.Todos.Single(x => x.Chave == RecursosDoDesign.PergunteAoCdml).Should().Match<DefinicaoDeRecurso>(x => x.LigadoPorPadrao && x.NovoDesde == "v111" && x.Area == "Equipe");
    }
}
