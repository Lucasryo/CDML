using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Recepcao.ReceberNoBalcao;

namespace CDML.Testes.Telas;

/// <summary>O recebimento embutido (v13): sem pop-out próprio, dentro de quem hospeda, com a ação dita por ele.</summary>
public class ReceberEmbutidoTests : ContextoDasTelas
{
    [Fact]
    public async Task Embutido_nao_abre_pop_out_e_a_acao_diz_o_que_quem_hospeda_pediu()
    {
        var marta = (await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(Services.GetRequiredService<IRelogio>().Hoje))
            .Itens.Single(a => a.Paciente == "Marta Coelho Dias");
        var t = RenderComponent<Tela>(p => p.Add(x => x.AgendamentoId, marta.AgendamentoId).Add(x => x.Embutido, true)
            .Add(x => x.RotuloDaAcao, total => $"Receber {total} e registrar chegada").Add(x => x.RotuloDoCancelar, "Só registrar a chegada"));
        Esperar(t, () => t.FindAll("[data-pe-do-receber] button").Count > 0 && t.FindAll("[data-estado=carregando]").Count == 0);
        t.FindAll(".sobreposto").Should().BeEmpty("embutido: o pop-out é o de quem hospeda");
        t.FindAll("[data-receber-embutido]").Should().ContainSingle();
        var botoes = t.FindAll("[data-pe-do-receber] button").Select(b => b.TextContent.Trim()).ToList();
        if (t.FindAll("[data-acao=receber]").Count == 1)
        {
            t.Find("[data-acao=receber]").TextContent.Should().EndWith("e registrar chegada");
            botoes.Should().Contain("Só registrar a chegada");
        }
    }
}
