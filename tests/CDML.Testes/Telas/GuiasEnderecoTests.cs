using Bunit;
using Bunit.TestDoubles;
using CDML.Dominio.Faturamento;
using CDML.Web.Contratos;
using CDML.Web.Previa;
using CDML.Web.Telas.Faturamento;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Os links do Painel do faturamento chegam à tela Guias (prévia, hoje 12/11/2026): cada parâmetro do endereço vira filtro ou
/// abre o que pede, e o filtro trocado na tela volta ao endereço com replace.
/// </summary>
public class GuiasEnderecoTests : ContextoDasTelas
{
    private FakeNavigationManager Nav => Services.GetRequiredService<FakeNavigationManager>();

    private IRenderedComponent<Guias> Abrir(string consulta)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"faturamento/guias{consulta}");
        var t = RenderComponent<Guias>();
        Esperar(t, () => t.FindAll("[data-total]").Count > 0 && (t.FindAll("li[data-guia]").Count > 0 || t.FindAll(".vazio").Count > 0));
        return t;
    }

    private static IEnumerable<string> Situacoes(IRenderedFragment t) => t.FindAll("li[data-guia]").Select(l => l.GetAttribute("data-situacao-guia")!).Distinct();

    [Theory]
    [InlineData("rascunho", 6)]
    [InlineData("pronta", 5)]
    [InlineData("baixada", 5)]
    [InlineData("paga", 3)]
    public void Situacao_no_endereco_filtra_a_lista_e_marca_o_chip(string situacao, int linhas)
    {
        var t = Abrir($"?situacao={situacao}");
        Esperar(t, () => t.FindAll("li[data-guia]").Count == linhas);
        Situacoes(t).Should().Equal(situacao);
        t.Find($"#aba-{situacao}").GetAttribute("aria-selected").Should().Be("true");
    }

    [Fact]
    public void Convenio_no_endereco_filtra_pelo_convenio()
    {
        var b = Services.GetRequiredService<BancoDasGuiasDaPrevia>();
        var convenioB = b.Convenios.Single(c => c.Nome == "Convênio Fictício B").Convenio.Id;
        var t = Abrir($"?convenio={convenioB}");
        Esperar(t, () => t.FindAll("li[data-guia]").Count == 6);   // as 4 do ciclo, a 144 (glosada em recurso) e a 139 (recurso respondido em parte)
        t.FindAll(".linha-guia__convenio").Should().OnlyContain(c => c.TextContent.EndsWith("Convênio Fictício B", StringComparison.Ordinal));
        t.Find("#filtro-g-convenio").TextContent.Should().Be("Convênio Fictício B", "a pílula do filtro diz o convênio escolhido");
        t.Find("[data-chip-filtro=convenio]").TextContent.Should().Contain("Convênio: Convênio Fictício B");
    }

    [Fact]
    public async Task Prazo_vencido_no_endereco_deixa_so_as_guias_com_o_prazo_de_envio_vencido()
    {
        var b = Services.GetRequiredService<BancoDasGuiasDaPrevia>();
        var convenioB = b.Convenios.Single(c => c.Nome == "Convênio Fictício B").Convenio;   // prazo de envio de 30 dias
        var paciente = b.Pacientes.First();
        await Services.GetRequiredService<IGuiasNaTela>().CriarAsync(new DadosDaGuia(TipoDeGuia.Consulta, convenioB.Id, paciente.Id, paciente.Nome, "B1", new DateOnly(2027, 1, 1),
            new DateOnly(2026, 9, 30), BancoDasGuiasDaPrevia.Patricia, null, null, [("10101012", null, 1)], null, TipoDeConsulta.Primeira));

        var t = Abrir("?prazo=vencido");
        Esperar(t, () => t.FindAll("li[data-guia]").Count == 1);
        t.Find("[data-chip-prazo]").GetAttribute("data-prazo").Should().Be("vencido");
        t.Find("[data-filtro=prazo]").TextContent.Should().Contain("Prazo de envio vencido");

        t.Find("[data-filtro=prazo]").Click();
        Esperar(t, () => t.FindAll("li[data-guia]").Count == 10 && t.Find("[data-pagina-contagem]").TextContent == "1–10 de 26");   // a primeira página (10) das 26: 18 do ciclo, 7 glosadas (5 em recurso, 1 paga pelo recurso e 1 perda) e a criada acima
        Nav.Uri.Should().NotContain("prazo=");
    }

    [Fact]
    public void Pendencia_no_endereco_deixa_so_os_rascunhos_com_pendencia()
    {
        var t = Abrir("?situacao=rascunho&pendencia=1");
        Esperar(t, () => t.FindAll("li[data-guia]").Count == 3);
        t.FindAll("li[data-guia]").Should().OnlyContain(l => l.GetAttribute("data-acao") == "Resolver");
        t.Find("[data-filtro=pendencia]").Should().NotBeNull();
    }

    [Fact]
    public void Lote_no_endereco_marca_as_prontas_e_abre_a_selecao_do_lote()
    {
        var t = Abrir("?lote=1");
        Esperar(t, () => t.FindAll("[data-lote-campo]").Count == 5);
        t.FindAll("li[data-guia][data-marcada=true]").Should().HaveCount(5);
        t.Find("[data-barra-lote]").TextContent.Should().Contain("5 guias");
        Nav.Uri.Should().NotContain("lote=", "o pedido sai do endereço depois de atendido").And.Contain("situacao=pronta");
    }

    [Fact]
    public void Guia_no_endereco_abre_a_guia_com_a_trilha()
    {
        var b = Services.GetRequiredService<BancoDasGuiasDaPrevia>();
        var guia = b.Guias.Single(g => g.Numero == 159);
        var t = Abrir($"?guia={guia.Id}");
        Esperar(t, () => t.FindAll("[data-trilha-guia]").Count == 1);
        t.FindAll("li[data-guia]").Should().ContainSingle(l => l.GetAttribute("data-guia") == guia.Id.ToString());
        t.Find("li[data-aberta] .titulo__nome").TextContent.Should().Be(guia.PacienteNome);
        Nav.Uri.Should().NotContain("guia=").And.NotContain("busca=", "a busca fica na tela, fora do endereço (v114, LGPD)");
    }

    [Fact]
    public void Acao_nova_no_endereco_abre_a_nova_guia()
    {
        var t = Abrir("?acao=nova");
        Esperar(t, () => t.FindAll("[data-nova-guia]").Count == 1);
        Nav.Uri.Should().NotContain("acao=");
    }

    [Fact]
    public void Filtro_trocado_na_tela_volta_ao_endereco_com_replace()
    {
        var t = Abrir("");
        Esperar(t, () => t.FindAll("li[data-guia]").Count == 10 && t.Find("[data-pagina-contagem]").TextContent == "1–10 de 25");   // 18 do ciclo e 7 glosadas (5 em recurso, 1 paga pelo recurso e 1 perda)
        t.Find("#aba-pronta").Click();
        Esperar(t, () => Nav.Uri.Contains("situacao=pronta", StringComparison.Ordinal));
        EscolherNoChip(t, "filtro-g-tipo", "SP/SADT");
        Esperar(t, () => Nav.Uri.Contains("tipo=SpSadt", StringComparison.Ordinal) && t.FindAll("li[data-guia]").Count == 4);
        Nav.History.Take(2).Should().OnlyContain(h => h.Options.ReplaceHistoryEntry, "a troca de filtro não empilha o histórico: o voltar sai da tela");

        // O voltar do navegador (endereço novo, de fora) reaplica o filtro
        Nav.NavigateTo("faturamento/guias?situacao=paga");
        Esperar(t, () => t.FindAll("li[data-guia]").Count == 3);
        t.Find("#aba-paga").GetAttribute("aria-selected").Should().Be("true");
    }
}
