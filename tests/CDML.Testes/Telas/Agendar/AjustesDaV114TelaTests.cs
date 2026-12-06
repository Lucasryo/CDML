using AngleSharp.Dom;
using Bunit;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;

namespace CDML.Testes.Telas;

/// <summary>
/// v114 (dono, 05/12/2026, vendo a produção com a cliente): a marca do primeiro horário a partir de agora diz "Próximo" (o "Agora"
/// em cima de 10:00 às 09:33 parecia a hora errada) e o "Convênio" do guia Agendar saiu do fim do passo 2: fica na coluna da
/// direita, logo abaixo do resumo; numa coluna só (celular), antes dos horários. Sobre a prévia (quinta, 12/11/2026, 10h).
/// Prova negativa: com o rótulo "Agora" ou com o campo depois dos horários (a main 8c6af85a), os três testes caem.
/// </summary>
public class AjustesDaV114TelaTests : ContextoDasTelas
{
    private IRenderedComponent<T> Abrir<T>(Func<IRenderedComponent<T>, bool> pronto)
        where T : IComponent
    {
        var t = RenderComponent<T>();
        Esperar(t, () => pronto(t));
        return t;
    }

    [Fact]
    public void A_marca_do_primeiro_horario_a_partir_de_agora_diz_Proximo()
    {
        var t = Abrir<RecepcaoDoDia>(x => x.FindAll("tr[data-linha]").Count > 0);
        var marcas = t.FindAll("[data-recepcao-lista] [data-marca-agora]");
        marcas.Should().ContainSingle("a marca é uma só, no primeiro horário a partir de agora");
        marcas[0].TextContent.Trim().Should().Be("Próximo");
        marcas[0].Closest("tr")!.HasAttribute("data-agora").Should().BeTrue("a regra de onde a marca fica não mudou");
        marcas[0].Closest("tr")!.TextContent.Should().NotContain("Cancelado", "o próximo é quem ainda vem: o cancelado não leva a marca");
        t.FindAll("[data-recepcao-lista] td[data-horario]").Should().NotContain(c => c.TextContent.Contains("Agora", StringComparison.Ordinal),
            "na coluna do horário, \"Agora\" ao lado de uma hora que ainda não chegou confunde");
    }

    [Fact]
    public void No_guia_Agendar_o_convenio_fica_na_coluna_da_direita_abaixo_do_resumo()
    {
        var t = NoPasso2();
        t.FindAll("#fa-convenio").Should().ContainSingle("um campo só");
        var campo = t.Find("#fa-convenio");
        campo.Closest("[data-fluxo-lado]").Should().NotBeNull("em duas colunas o convênio mora na coluna do resumo");
        campo.Closest("[data-passo-quando]").Should().BeNull("e não mais no fim da coluna dos horários");
        Depois(t.Find("[data-fluxo-lado] [data-resumo-do-fluxo]"), campo).Should().BeTrue("logo abaixo do resumo, que reage à escolha");
        campo.GetAttribute("data-valor").Should().Be("particular", "nenhuma regra mudou: nasce particular");
    }

    [Fact]
    public void Numa_coluna_so_o_convenio_fica_antes_dos_horarios()
    {
        JSInterop.Setup<bool>("cdml.lista.emCartoes").SetResult(true);
        var t = NoPasso2();
        Esperar(t, () => t.FindAll("[data-passo-quando] #fa-convenio").Count == 1);
        t.FindAll("#fa-convenio").Should().ContainSingle("um campo só, num lugar ou no outro");
        t.FindAll("[data-fluxo-lado] #fa-convenio").Should().BeEmpty();
        // A ordem no documento (a do Tab): profissional, convênio, horários.
        var passo = t.Find("[data-passo-quando]").InnerHtml;
        var (com, convenio, horarios) = (Onde(passo, "id=\"fa-com\""), Onde(passo, "id=\"fa-convenio\""), Onde(passo, "data-escolha-de-horario=\"fa-quando\""));
        convenio.Should().BeGreaterThan(com, "depois do profissional e do tipo");
        horarios.Should().BeGreaterThan(convenio, "antes da lista de horários, não no fim");
    }

    /// <summary>O guia aberto por um livre da Agenda, com um paciente cadastrado na hora: o passo 2 com o profissional escolhido.</summary>
    private IRenderedComponent<Agenda> NoPasso2()
    {
        var t = Abrir<Agenda>(x => x.FindAll("button.livre:not(.livre--espera)").Count > 0);
        NaFila(t, () => t.FindAll("button.livre:not(.livre--espera)")[0].Click());
        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar] #ep-busca").Count == 1);
        NaFila(t, () => t.Find("#ep-busca").Input("Paciente Inventada Da Direita"));
        NaFila(t, () => t.Find("[data-acao=pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("[data-pre-cadastro]").Count == 1);
        NaFila(t, () => t.Find("#pr-nascimento").Change("10/03/1990"));
        NaFila(t, () => t.Find("#pr-telefone").Input("(00) 90000-4114"));
        NaFila(t, () => t.Find("[data-acao=salvar-pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=paciente-agendar][data-passo='2'] #fa-convenio").Count == 1);
        return t;
    }

    private static int Onde(string html, string trecho)
    {
        var i = html.IndexOf(trecho, StringComparison.Ordinal);
        i.Should().BeGreaterThanOrEqualTo(0, $"o passo tem {trecho}");
        return i;
    }

    /// <summary>O segundo vem depois do primeiro na ordem do documento (a ordem do Tab).</summary>
    private static bool Depois(IElement primeiro, IElement segundo) =>
        primeiro.CompareDocumentPosition(segundo).HasFlag(DocumentPositions.Following);
}
