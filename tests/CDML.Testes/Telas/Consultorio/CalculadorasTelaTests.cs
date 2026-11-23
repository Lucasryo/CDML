using Bunit;
using CDML.Dominio.Recepcao;
using CDML.Web.Telas.Consultorio.Calculadoras;
using FluentAssertions;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// As calculadoras do atendimento (pedido do dono, 22/11/2026): abrem com o que o atendimento sabe, calculam enquanto a pessoa
/// digita, dizem o que falta e inserem o texto na evolução pelo cdmlDitado.inserir.
/// </summary>
public class CalculadorasTelaTests : ContextoDasTelas
{
    private static readonly DateOnly Hoje = new(2026, 11, 22);

    private IRenderedComponent<Calculadoras> Calc(string? peso = "70", int? altura = 175, int? idade = 60, SexoDoPaciente sexo = SexoDoPaciente.Feminino, bool ligado = true) =>
        RenderComponent<Calculadoras>(p => p.Add(c => c.Alvo, "at-texto").Add(c => c.Ligado, ligado).Add(c => c.Peso, peso).Add(c => c.AlturaCm, altura)
            .Add(c => c.Idade, idade).Add(c => c.Sexo, sexo).Add(c => c.Hoje, Hoje));

    private static void Abrir(IRenderedComponent<Calculadoras> t)
    {
        NaFila(t, () => t.Find("[data-acao=calculadoras]").Click());
        Esperar(t, () => t.FindAll("[data-calculadoras]").Count == 1);
    }

    [Fact]
    public void Calculadoras_abrem_com_o_peso_e_a_altura_do_atendimento_e_ja_trazem_o_imc()
    {
        var t = Calc();
        Abrir(t);
        t.Find("[data-calculadoras]").TextContent.Should().Contain("Apoio ao cálculo; confira antes de prescrever.");
        t.Find("#calc-peso").GetAttribute("value").Should().Be("70");
        t.Find("#calc-altura").GetAttribute("value").Should().Be("175");
        t.Find("[data-valor-do-calculo]").TextContent.Should().Be("22,9 kg/m²");
        t.Markup.Should().Contain("Do atendimento; confira.");
    }

    [Fact]
    public void Inserir_na_evolucao_manda_o_texto_com_a_formula_para_o_campo_e_fecha()
    {
        JSInterop.Setup<bool>("cdmlDitado.inserir", _ => true).SetResult(true);
        var t = Calc();
        Abrir(t);
        NaFila(t, () => t.Find("[data-acao=inserir-na-evolucao]").Click());
        Esperar(t, () => t.FindAll("[data-calculadoras]").Count == 0);
        var chamada = JSInterop.Invocations["cdmlDitado.inserir"].Single();
        chamada.Arguments.Should().Equal("at-texto", "IMC: 22,9 kg/m² (adequado, adulto). Peso 70 kg ÷ altura 1,75 m².", true);
    }

    [Fact]
    public void Sem_o_que_falta_diz_o_que_preencher_e_nao_deixa_inserir()
    {
        var t = Calc(peso: null, altura: null, sexo: SexoDoPaciente.NaoInformado);
        Abrir(t);
        t.Find("[data-falta-para-calcular]").TextContent.Should().Be("Preencha o peso e a altura para calcular.");
        t.Find("[data-acao=inserir-na-evolucao]").HasAttribute("disabled").Should().BeTrue();
        t.FindAll(".erro-msg").Should().BeEmpty("campo em branco não é erro: só falta");

        NaFila(t, () => t.Find("[data-calculadora=clearance]").Click());
        NaFila(t, () => t.Find("#calc-peso").Input("72"));
        NaFila(t, () => t.Find("#calc-creatinina").Input("1,0"));
        t.Find("[data-falta-para-calcular]").TextContent.Should().Be("Preencha o sexo para calcular.", "a ficha não diz o sexo: a pessoa escolhe, nunca um palpite");
    }

    [Fact]
    public void Dose_por_peso_mostra_o_alerta_da_dose_maxima_e_o_valor_errado_marca_o_campo()
    {
        var t = Calc(peso: "80");
        Abrir(t);
        NaFila(t, () => t.Find("[data-calculadora=dose]").Click());
        NaFila(t, () => t.Find("#calc-mgkg").Input("15"));
        NaFila(t, () => t.Find("#calc-max").Input("1000"));
        t.Find("[data-valor-do-calculo]").TextContent.Should().Be("1000 mg");
        t.Find("[data-alerta-do-calculo]").TextContent.Should().Contain("A conta deu 1200 mg");

        NaFila(t, () => t.Find("#calc-peso").Input("900"));
        t.Markup.Should().Contain("Informe o peso em kg, de 0,3 a 400.");
        t.FindAll("[data-valor-do-calculo]").Should().BeEmpty();
    }

    [Fact]
    public void Idade_gestacional_pela_dum()
    {
        var t = Calc();
        Abrir(t);
        NaFila(t, () => t.Find("[data-calculadora=gestacao]").Click());
        NaFila(t, () => t.Find("#calc-dum").Change("01/08/2026"));
        t.Find("[data-valor-do-calculo]").TextContent.Should().Be("16 semanas e 1 dia");
        t.Find("[data-texto-do-calculo]").TextContent.Should().Contain("DPP (Naegele, DUM + 280 dias): 08/05/2027");
    }

    [Fact]
    public void Recurso_desligado_tira_o_botao()
    {
        Calc(ligado: false).FindAll("[data-acao=calculadoras]").Should().BeEmpty();
    }
}
