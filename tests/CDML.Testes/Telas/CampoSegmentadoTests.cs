using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Web;

namespace CDML.Testes.Telas;

/// <summary>O campo segmentado (CampoSegmentado): grupo de rádio acessível, Tab só na escolhida, setas trocam, erro descrito, no máximo 4 opções. Dados inventados.</summary>
public class CampoSegmentadoTests : ContextoDasTelas
{
    private static readonly IReadOnlyList<Opcao> Tipos = [new("f", "Fornecedor"), new("p", "Paciente"), new("o", "Outro")];

    private IRenderedComponent<CampoSegmentado> Campo(List<string?> escolhas, string? valor = null, string? erro = null)
    {
        IRenderedComponent<CampoSegmentado>? campo = null;
        campo = RenderComponent<CampoSegmentado>(p => p.Add(c => c.Rotulo, "É").Add(c => c.Id, "seg").Add(c => c.Opcoes, Tipos).Add(c => c.Valor, valor).Add(c => c.Erro, erro)
            .Add(c => c.ValorChanged, v => { escolhas.Add(v); campo!.SetParametersAndRender(q => q.Add(c => c.Valor, v)); }));
        return campo;
    }

    [Fact]
    public void E_um_grupo_de_radio_com_o_rotulo_e_so_a_escolhida_entra_no_Tab()
    {
        var t = Campo([], "p");
        var grupo = t.Find("#seg");
        grupo.GetAttribute("role").Should().Be("radiogroup");
        grupo.GetAttribute("aria-labelledby").Should().Be("seg-rotulo");
        t.Find("#seg-rotulo").TextContent.Should().Contain("É");
        t.FindAll("[role=radio]").Select(b => (b.GetAttribute("aria-checked"), b.GetAttribute("tabindex")))
            .Should().Equal(("false", "-1"), ("true", "0"), ("false", "-1"));
    }

    [Fact]
    public void Sem_escolha_a_primeira_entra_no_Tab_e_clicar_escolhe()
    {
        var escolhas = new List<string?>();
        var t = Campo(escolhas);
        t.FindAll("[role=radio]")[0].GetAttribute("tabindex").Should().Be("0");
        t.FindAll("[role=radio]").Should().OnlyContain(b => b.GetAttribute("aria-checked") == "false", "o sistema não escolhe por palpite");
        t.Find("#seg-o").Click();
        escolhas.Should().Equal("o");
        t.Find("#seg-o").GetAttribute("aria-checked").Should().Be("true");
    }

    [Fact]
    public void Setas_trocam_a_escolha_dando_a_volta_e_Home_End_vao_as_pontas()
    {
        var escolhas = new List<string?>();
        var t = Campo(escolhas, "f");
        t.Find("#seg").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        t.Find("#seg").KeyDown(new KeyboardEventArgs { Key = "ArrowLeft" });
        t.Find("#seg").KeyDown(new KeyboardEventArgs { Key = "ArrowLeft" });
        t.Find("#seg").KeyDown(new KeyboardEventArgs { Key = "Home" });
        t.Find("#seg").KeyDown(new KeyboardEventArgs { Key = "End" });
        escolhas.Should().Equal("p", "f", "o", "f", "o");
    }

    [Fact]
    public void Com_erro_o_grupo_fica_invalido_e_descrito_pela_frase()
    {
        var t = Campo([], erro: "Escolha o tipo.");
        t.Find("#seg").GetAttribute("aria-invalid").Should().Be("true");
        t.Find("#seg").GetAttribute("aria-describedby").Should().Be("seg-erro");
        t.Find("#seg-erro").TextContent.Should().Contain("Escolha o tipo.");
    }

    [Fact]
    public void No_navegador_as_setas_do_segmentado_nao_rolam_a_pagina_nem_a_janela()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "CDML.sln"))) raiz = raiz.Parent;
        var js = File.ReadAllText(Path.Combine(raiz!.FullName, "src", "CDML.Web", "wwwroot", "js", "cdml.js"));
        var segmentado = js.IndexOf("closest('.segmentos')", StringComparison.Ordinal);
        segmentado.Should().BeGreaterThan(0, "o cdml.js segura as setas, Home e End dentro do segmentado");
        segmentado.Should().BeLessThan(js.IndexOf("if (digitando() || algoFlutuando()", StringComparison.Ordinal),
            "vale também dentro de pop-out (algo flutuando), onde o segmentado mora");
    }

    [Fact]
    public void Mais_de_quatro_opcoes_e_CampoEscolha()
    {
        var cinco = Enumerable.Range(1, 5).Select(i => new Opcao($"{i}", $"Opção {i}")).ToList();
        var abrir = () => RenderComponent<CampoSegmentado>(p => p.Add(c => c.Rotulo, "Muitas").Add(c => c.Id, "m").Add(c => c.Opcoes, cinco));
        abrir.Should().Throw<InvalidOperationException>().WithMessage("*use o CampoEscolha*");
    }
}
