using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Recepcao.ReceberNoBalcao;

namespace CDML.Testes.Telas;

/// <summary>B10 (v13): o código PIX acompanha o total; desconto e valor errados dizem o motivo junto do campo.</summary>
public class ReceberNoBalcaoTests : ContextoDasTelas
{
    private async Task<IRenderedComponent<Tela>> AbrirAsync()
    {
        var marta = (await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(Services.GetRequiredService<IRelogio>().Hoje))
            .Itens.Single(a => a.Paciente == "Marta Coelho Dias");
        var t = RenderComponent<Tela>(p => p.Add(x => x.AgendamentoId, marta.AgendamentoId));
        Esperar(t, () => t.FindAll("#rb-desconto").Count == 1 || t.FindAll("[data-valor-da-tabela]").Count == 1);
        return t;
    }

    [Fact]
    public async Task Desconto_maior_que_o_valor_diz_o_motivo_e_desliga_o_receber()
    {
        var t = await AbrirAsync();
        NaFila(t, () => t.Find("#rb-desconto").Change("400,00"));
        Esperar(t, () => t.FindAll("#rb-desconto-erro").Count == 1);
        t.Find("#rb-desconto-erro").TextContent.Should().Contain("menor que o valor");
        t.Find("[data-acao=receber]").HasAttribute("disabled").Should().BeTrue();
    }

    [Fact]
    public async Task O_codigo_pix_acompanha_o_desconto()
    {
        var t = await AbrirAsync();
        NaFila(t, () => t.Find("[data-forma=pix]").Click());
        Esperar(t, () => t.FindAll("[data-extra=pix] strong").Count == 1);
        t.Find("[data-extra=pix] strong").TextContent.Should().Contain("350,00");
        NaFila(t, () => t.Find("#rb-desconto").Change("50,00"));
        Esperar(t, () => t.Markup.Contains("PIX de <strong>R$", StringComparison.Ordinal) && t.Find("[data-extra=pix] strong").TextContent.Contains("300,00", StringComparison.Ordinal));
    }
}
