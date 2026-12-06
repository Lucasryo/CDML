using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>UI 10: cada tela tem um "?". O Atendimento não tinha; a Agenda ganha o termo do pop-out que vem do Ctrl K.</summary>
public class AjudaDoAtendimentoEDaAgendaTests : ContextoDasTelas
{
    private static string[] TermosAbertos(IRenderedFragment t)
    {
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle("toda tela tem o seu \"?\"");
        NaFila(t, () => t.Find("[data-ajuda-da-tela]").Click());
        Esperar(t, () => t.FindAll(".ajuda-tela__termos dt").Count > 0);
        return t.FindAll(".ajuda-tela__termos dt").Select(d => d.TextContent).ToArray();
    }

    [Fact]
    public async Task O_atendimento_tem_o_interrogacao_com_modelo_sala_e_assistente()
    {
        VerComoProfissional();
        var servico = Services.GetRequiredService<IConsultorioNaTela>();
        var fila = await servico.FilaAsync();
        var r = await servico.IniciarAsync(fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando).AgendamentoId);
        r.Ok.Should().BeTrue(r.Mensagem);

        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, r.Id!.Value));
        Esperar(t, () => t.FindAll("[data-faixa]").Count > 0);
        t.FindAll("[data-faixa] [data-ajuda-da-tela]").Should().ContainSingle("o \"?\" fica junto do nome do paciente, na faixa");
        TermosAbertos(t).Should().Equal("Usar modelo", "Abrir a sala", "Assistente");
        t.Find(".ajuda-tela__termos").TextContent.Should().Contain("F2").And.Contain("só entra no prontuário com o seu clique");
    }

    [Fact]
    public void A_agenda_explica_o_pop_out_que_vem_do_comando()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("recepcao/agenda");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll("h2[data-dia]").Count > 0);
        TermosAbertos(t).Should().Contain("Do comando · confira");
        t.Find(".ajuda-tela__termos").TextContent.Should().Contain("Ctrl K").And.Contain("nada é gravado sem o seu clique");
    }
}
