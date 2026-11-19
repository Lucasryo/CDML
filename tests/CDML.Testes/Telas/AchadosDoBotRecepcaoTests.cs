using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Achados da Bot Recepção na produção de teste (19/11, dados fictícios), reproduzidos sobre a prévia (hoje é quinta,
/// 12/11/2026, 10h).
/// </summary>
public class AchadosDoBotRecepcaoTests : ContextoDasTelas
{
    private IRenderedComponent<Agenda> AgendarParticularNovo(string nome)
    {
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll("button.livre:not(.livre--espera)").Count > 0);
        NaFila(t, () => t.FindAll("button.livre:not(.livre--espera)")[0].Click());
        Esperar(t, () => t.FindAll("#ep-busca").Count == 1);
        NaFila(t, () => t.Find("#ep-busca").Input(nome));
        NaFila(t, () => t.Find("[data-acao=pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("[data-pre-cadastro]").Count == 1);
        NaFila(t, () => t.Find("#pr-nascimento").Change("10/03/1990"));
        NaFila(t, () => t.Find("#pr-telefone").Input("(00) 90000-4322"));
        NaFila(t, () => t.Find("[data-acao=salvar-pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("[data-paciente-escolhido]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=salvar-agendamento]").Click());
        return t;
    }

    [Fact]
    public async Task B42_com_o_caixa_fechado_o_agendar_particular_ainda_confirma_o_valor_e_diz_para_abrir_o_caixa()
    {
        // Na produção de teste o caixa do balcão não estava aberto: o pop-out fechava só com "Consulta marcada", sem o valor.
        var fechou = await Services.GetRequiredService<IBalcaoNaTela>().FecharCaixaAsync(490m, 0m, 0m, 0m);
        fechou.Ok.Should().BeTrue(fechou.Mensagem);

        var t = AgendarParticularNovo("Paciente Inventada Sem Caixa");

        Esperar(t, () => t.FindAll("[data-confirmacao-do-agendar]").Count == 1);
        t.Find("[data-agendado]").TextContent.Should().Contain("Agendado: Paciente Inventada Sem Caixa");
        t.Find("[data-confirmacao-do-agendar] dl").TextContent.Should().Contain("R$", "o valor do particular aparece mesmo sem caixa");
        t.Find("[data-caixa-fechado]").TextContent.Should().Contain("abra o seu caixa do balcão").And.Contain("se recebe na chegada");
        t.FindAll("[data-acao=receber-agora]").Should().BeEmpty("sem caixa aberto não há como receber agora");
        t.Find("[data-acao=receber-na-chegada]").ClassList.Should().Contain("botao--principal");
        ServicoDoBalcao.FraseDoCaixaFechado.Should().Be("Abra o seu caixa do balcão para receber.");
    }
}
