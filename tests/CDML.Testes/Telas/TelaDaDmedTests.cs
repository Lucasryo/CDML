using Bunit;
using FluentAssertions;
using Tela = CDML.Web.Telas.Financeiro.TelaDaDmed;

namespace CDML.Testes.Telas;

/// <summary>DMED sobre a prévia: só os anos que o leiaute aceita, o erro do e-mail no campo e o declarante que sobrevive à ida à ficha.</summary>
public class TelaDaDmedTests : ContextoDasTelas
{
    private IRenderedComponent<Tela> Abrir()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-dmed-declarante]").Count == 1);
        return t;
    }

    [Fact]
    public void A_lista_de_anos_so_oferece_o_que_o_PGD_aceita()
    {
        var t = Abrir();
        var anos = t.FindAll("#dmed-ano option").Select(o => o.GetAttribute("value")).Where(v => !string.IsNullOrEmpty(v)).Select(v => int.Parse(v!, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        anos.Should().NotBeEmpty().And.OnlyContain(a => a >= CDML.Dominio.Financeiro.Dmed.PrimeiroAnoCalendario && a <= CDML.Dominio.Financeiro.Dmed.AnoDeReferencia - 1);
    }

    [Fact]
    public void Erro_do_e_mail_fica_no_campo_e_o_declarante_volta_preenchido()
    {
        ResponderSimATudo();
        var t = Abrir();
        NaFila(t, () => t.Find("#dmed-cnpj").Input("11222333000181"));
        NaFila(t, () => t.Find("#dmed-nome").Input("Clínica Exemplo Ltda"));
        NaFila(t, () => t.Find("#dmed-cpf-resp").Input("52998224725"));
        NaFila(t, () => t.Find("#dmed-cpf-pre").Input("11144477735"));
        NaFila(t, () => t.Find("#dmed-nome-pre").Input("Contador Exemplo"));
        NaFila(t, () => t.Find("#dmed-ddd").Input("21"));
        NaFila(t, () => t.Find("#dmed-tel").Input("990001234"));
        NaFila(t, () => t.Find("#dmed-email").Input("contador"));
        NaFila(t, () => t.Find("[data-acao=gerar-dmed]").Click());
        Esperar(t, () => t.FindAll("#dmed-email-erro").Count == 1);

        // Ir à ficha do paciente e voltar: a tela nasce de novo no mesmo circuito, com o que foi digitado.
        DisposeComponents();
        var volta = Abrir();
        volta.Find("#dmed-cnpj").GetAttribute("value").Should().Be("11222333000181");
        volta.Find("#dmed-nome-pre").GetAttribute("value").Should().Be("Contador Exemplo");
    }
}
