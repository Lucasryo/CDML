using System.Text.Json;
using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.JSInterop;

namespace CDML.Testes.Telas;

/// <summary>
/// O componente Trilha (Trilha viva): o estado vira marcação acessível, as ações voltam como callback e a camada de movimento
/// (window.cdmlTrilha) é criada, atualizada e destruída. JS falso: bUnit não tem navegador.
/// </summary>
public class TrilhaTests : TestContext
{
    private static readonly JsonSerializerOptions ComoONavegador = new(JsonSerializerDefaults.Web);
    private static readonly DateTimeOffset Agora = new(2026, 11, 13, 10, 0, 0, TimeSpan.FromHours(-3));

    private static EstadoTrilha Conciliacao(EstadoDaEtapa quarta = EstadoDaEtapa.Atual, string? anuncio = "Lendo o extrato") => new(
        "Importar extrato",
        [
            new("arquivo", "Arquivo escolhido", EstadoDaEtapa.Feita, "extrato-outubro.ofx"),
            new("linhas", "Linhas lidas", EstadoDaEtapa.Feita, "42 linhas", Subs: [new("Entram", "40"), new("Já importadas", "2")]),
            new("pares", "Pares sugeridos", EstadoDaEtapa.Feita, "3 pares"),
            quarta == EstadoDaEtapa.Falha
                ? new("confirmar", "Confirmar", EstadoDaEtapa.Falha, "Nada foi confirmado", "Falhou", new AcaoDaEtapa("tentar", "Tentar de novo"))
                : new("confirmar", "Confirmar", quarta, null, "Conferindo", InicioDaEtapa: Agora),
            new("diferenca", "Explicar a diferença", EstadoDaEtapa.Pendente),
        ],
        "Banco Exemplo · conta movimento",
        Anuncio: anuncio);

    [Fact]
    public void Sem_a_camada_de_movimento_mostra_a_trilha_estatica_e_acessivel()
    {
        JSInterop.Mode = JSRuntimeMode.Loose; // criar devolve 0: a camada "não carregou"

        var t = RenderComponent<Trilha>(p => p.Add(x => x.Estado, Conciliacao()));

        var contador = t.Find(".trilha__contador");
        contador.GetAttribute("aria-label").Should().Be("3 de 5 etapas concluídas");
        contador.TextContent.Should().Be("3/5");
        t.Find(".trilha__titulo").TextContent.Should().Be("Importar extrato · Banco Exemplo · conta movimento");
        t.FindAll("ol.trilha__lista > li").Should().HaveCount(5);
        var atual = t.Find("li.etapa--atual");
        atual.GetAttribute("data-id").Should().Be("confirmar");
        t.FindAll(".etapa__leitor, .so-leitor.etapa__leitor").Should().BeEmpty("D053: o estado vai só no nome do botão");
        atual.QuerySelector(".etapa__selo")!.TextContent.Should().Be("Conferindo");
        t.FindAll(".etapa--feita .etapa__linha").Select(e => e.GetAttribute("aria-label")).Should().AllSatisfy(n => n.Should().Contain(", concluída"));
        t.Find("ol.trilha__lista").TextContent.Should().NotContain(" ,");
        t.Find(".etapa--pendente .etapa__linha").GetAttribute("aria-label").Should().Contain(", pendente");
        // B18: o nome do botão é montado inteiro, sem o espaço que o navegador punha antes da vírgula ("Conferir , atual").
        t.FindAll(".etapa__linha").Select(b => b.GetAttribute("aria-label")).Should().AllSatisfy(n =>
        {
            n.Should().NotBeNullOrWhiteSpace();
            n.Should().NotContain(" ,");
        });
        atual.QuerySelector(".etapa__linha")!.GetAttribute("aria-label").Should().StartWith(
            atual.QuerySelector(".etapa__rot")!.TextContent + ", atual");
        var aviso = t.Find("[data-trilha-aviso]");
        aviso.GetAttribute("aria-live").Should().Be("polite");
        aviso.TextContent.Should().Be("Lendo o extrato");
    }

    [Fact]
    public void Falha_mostra_o_selo_o_detalhe_e_Tentar_de_novo_e_a_acao_volta_como_callback()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        AcaoNaTrilha? recebida = null;

        var t = RenderComponent<Trilha>(p => p
            .Add(x => x.Estado, Conciliacao(EstadoDaEtapa.Falha))
            .Add(x => x.AoAgir, a => recebida = a));

        var falha = t.Find("li.etapa--falha");
        falha.QuerySelector(".etapa__linha")!.GetAttribute("aria-label").Should().Contain(", falhou");
        falha.QuerySelector(".etapa__selo")!.ClassList.Should().Contain("etapa__selo--falha");
        falha.QuerySelector(".etapa__det")!.TextContent.Should().Be("Nada foi confirmado");
        t.Find(".trilha__contador").TextContent.Should().Be("3/5", "a falha não avança a linha");

        falha.QuerySelector("[data-acao-trilha=tentar]")!.TextContent.Should().Be("Tentar de novo");
        t.Find("[data-acao-trilha=tentar]").Click();

        recebida.Should().Be(new AcaoNaTrilha("tentar", "confirmar"));
    }

    [Fact]
    public void Etapa_com_subetapas_abre_pelo_callback_e_mostra_as_subetapas_quando_o_estado_diz_aberta()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var abertas = new List<string?>();
        var estado = Conciliacao();
        var t = RenderComponent<Trilha>(p => p.Add(x => x.Estado, estado).Add(x => x.AoAbrir, e => abertas.Add(e)));

        t.Find("li[data-id=linhas] .etapa__linha").Click();
        abertas.Should().Equal("linhas");
        t.Find("li[data-id=pares] .etapa__linha").GetAttribute("aria-disabled").Should().Be("true", "sem subetapas não abre");

        t.SetParametersAndRender(p => p.Add(x => x.Estado, estado with { Aberta = "linhas" }));

        t.Find("li[data-id=linhas] .etapa__linha").GetAttribute("aria-expanded").Should().Be("true");
        t.FindAll("li[data-id=linhas] .sub").Select(s => s.TextContent).Should().Equal("Entram40", "Já importadas2");
        t.Find("li[data-id=linhas] .etapa__linha").Click();
        abertas.Should().Equal("linhas", null);
    }

    [Fact]
    public void Com_a_camada_de_movimento_cria_define_a_cada_estado_novo_e_destroi_no_Dispose()
    {
        JSInterop.Mode = JSRuntimeMode.Strict;
        JSInterop.Setup<int>("cdmlTrilha.criar", _ => true).SetResult(7);
        var definir = JSInterop.SetupVoid("cdmlTrilha.definir", _ => true);
        definir.SetVoidResult();
        var destruir = JSInterop.SetupVoid("cdmlTrilha.destruir", _ => true);
        destruir.SetVoidResult();

        var primeiro = Conciliacao();
        var t = RenderComponent<Trilha>(p => p.Add(x => x.Estado, primeiro));

        t.WaitForAssertion(() => definir.Invocations.Should().HaveCount(1));
        t.FindAll("[data-trilha-estatica]").Should().BeEmpty("a camada de movimento assumiu; o Blazor não desenha dentro dela");
        t.FindAll("[data-trilha-js]").Should().ContainSingle();
        definir.Invocations.ToList()[0].Arguments.Should().Equal(new object?[] { 7, primeiro });

        var segundo = Conciliacao(EstadoDaEtapa.Feita, "Etapa 4 concluída: 3 pares confirmados");
        t.SetParametersAndRender(p => p.Add(x => x.Estado, segundo));
        t.WaitForAssertion(() => definir.Invocations.Should().HaveCount(2));
        definir.Invocations.ToList()[1].Arguments.Should().Equal(new object?[] { 7, segundo });

        t.Render(); // mesmo estado: não manda de novo
        definir.Invocations.Should().HaveCount(2);

        DisposeComponents();
        destruir.Invocations.Should().ContainSingle().Which.Arguments.Should().Equal(new object?[] { 7 });
    }

    [Fact]
    public async Task Callbacks_chegam_pelos_metodos_que_o_navegador_chama()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        AcaoNaTrilha? agiu = null;
        string? abriu = "nada";
        var fechou = false;
        var t = RenderComponent<Trilha>(p => p
            .Add(x => x.Estado, Conciliacao())
            .Add(x => x.AoAgir, a => agiu = a)
            .Add(x => x.AoAbrir, e => abriu = e)
            .Add(x => x.AoFechar, () => fechou = true));

        await t.InvokeAsync(() => t.Instance.AgirPeloNavegadorAsync("ok", "confirmar"));
        await t.InvokeAsync(() => t.Instance.AbrirPeloNavegadorAsync(null));
        await t.InvokeAsync(() => t.Instance.FecharPeloNavegadorAsync());

        agiu.Should().Be(new AcaoNaTrilha("ok", "confirmar"));
        abriu.Should().BeNull();
        fechou.Should().BeTrue();
        typeof(Trilha).GetMethod(nameof(Trilha.AgirPeloNavegadorAsync))!.GetCustomAttributes(typeof(JSInvokableAttribute), false)
            .Cast<JSInvokableAttribute>().Single().Identifier.Should().Be("AoAgir", "é o nome que cdml-movimento.js chama");
    }

    [Fact]
    public void Se_a_camada_de_movimento_falhar_a_trilha_estatica_fica()
    {
        JSInterop.Mode = JSRuntimeMode.Strict;
        JSInterop.Setup<int>("cdmlTrilha.criar", _ => true).SetException(new JSException("cdmlTrilha is not defined"));

        var t = RenderComponent<Trilha>(p => p.Add(x => x.Estado, Conciliacao()));

        t.FindAll("[data-trilha-estatica]").Should().ContainSingle();
        DisposeComponents(); // sem id, não chama destruir (o Strict falharia se chamasse)
    }

    [Fact]
    public void O_estado_vai_ao_navegador_no_formato_da_camada_de_movimento()
    {
        var json = JsonSerializer.Serialize(Conciliacao(), ComoONavegador);
        using var doc = JsonDocument.Parse(json);
        var raiz = doc.RootElement;

        raiz.GetProperty("titulo").GetString().Should().Be("Importar extrato");
        raiz.TryGetProperty("concluidas", out _).Should().BeFalse("só o que a camada lê vai ao navegador");
        var etapas = raiz.GetProperty("etapas");
        etapas[0].GetProperty("estado").GetString().Should().Be("feita");
        etapas[3].GetProperty("estado").GetString().Should().Be("atual");
        etapas[3].GetProperty("inicio").GetInt64().Should().Be(Agora.ToUnixTimeMilliseconds());
        etapas[3].TryGetProperty("inicioDaEtapa", out _).Should().BeFalse();
        etapas[1].GetProperty("subs")[0].GetProperty("rotulo").GetString().Should().Be("Entram");
        etapas[4].GetProperty("estado").GetString().Should().Be("pendente");
    }
}
