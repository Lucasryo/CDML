using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Forms;

namespace CDML.Testes.Telas;

/// <summary>
/// Rodada v88 (Qualidade): no CI, o robô do anexo na ficha pôs o PDF no campo e nada aconteceu, sem mensagem. O InputFile do
/// Blazor só ouve a escolha depois que o JavaScript dele roda; antes disso, o arquivo se perde. O CampoDeArquivo nasce desligado
/// e só liga (e marca data-pronto) quando o Blazor termina de ligá-lo no navegador. JS falso: o "ligar" fica preso até o teste soltar.
/// </summary>
public class CampoDeArquivoTests : TestContext
{
    private const string Ligar = "Blazor._internal.InputFile.init";

    [Fact]
    public void Antes_de_o_Blazor_ligar_o_campo_ele_fica_desligado_e_sem_data_pronto()
    {
        JSInterop.SetupVoid(Ligar, _ => true);   // sem SetVoidResult: o "ligar" não termina

        var t = RenderComponent<CampoDeArquivo>(p => p.AddUnmatched("id", "fa-arquivo").Add(x => x.OnChange, (InputFileChangeEventArgs _) => { }));

        var campo = t.Find("#fa-arquivo");
        campo.HasAttribute("disabled").Should().BeTrue("a escolha feita agora se perderia em silêncio");
        campo.HasAttribute("data-pronto").Should().BeFalse();
    }

    [Fact]
    public void Depois_de_ligado_o_campo_aceita_a_escolha_e_marca_data_pronto()
    {
        var ligar = JSInterop.SetupVoid(Ligar, _ => true);

        var t = RenderComponent<CampoDeArquivo>(p => p.AddUnmatched("id", "fa-arquivo").AddUnmatched("class", "so-leitor"));
        ligar.SetVoidResult();

        t.WaitForAssertion(() =>
        {
            var campo = t.Find("#fa-arquivo");
            campo.HasAttribute("disabled").Should().BeFalse();
            campo.GetAttribute("data-pronto").Should().Be("true");
            campo.ClassList.Should().Contain("so-leitor", "os atributos de quem usa o campo continuam");
        });
        t.Instance.Pronto.Should().BeTrue();
    }
}
