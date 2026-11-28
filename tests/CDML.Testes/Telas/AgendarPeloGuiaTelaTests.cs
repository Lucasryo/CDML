using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Testes.Telas;

/// <summary>
/// v89 (dono, 28/11/2026): toda entrada de agendar abre o guia "Paciente novo + agendar", com o que a origem sabe já preenchido (o
/// livre da grade, o endereço dos retornos e da Minha agenda) e a Recepção do dia tem "Agendar" como ação principal. Sobre a prévia
/// (quinta, 12/11/2026, 10h). Dados fictícios.
/// </summary>
public class AgendarPeloGuiaTelaTests : ContextoDasTelas
{
    private const string Fluxo = "[data-fluxo=paciente-agendar]";

    /// <summary>A recepção que pode tudo, menos agendar.</summary>
    private sealed class SemAgendar : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Recepção Exemplo Sem Agendar";
        public bool Pode(string permissao) => permissao != P.Agendar;
    }

    [Fact]
    public async Task O_livre_da_grade_abre_o_guia_com_o_profissional_e_o_dia_e_o_paciente_leva_ao_passo_2()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll("button.livre:not(.livre--espera)").Count > 0);
        NaFila(t, () => t.FindAll("button.livre:not(.livre--espera)")[0].Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='1'] #ep-busca").Count == 1);
        t.FindAll("[data-flutuante=agendar]").Should().BeEmpty("o pop-out antigo saiu: o livre abre o guia");

        NaFila(t, () => t.Find("#ep-busca").Input("Helena"));
        Esperar(t, () => t.FindAll($"[data-achado='{helena.PacienteId}']").Count == 1);
        NaFila(t, () => t.Find($"[data-achado='{helena.PacienteId}']").Click());
        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] #fa-com").Count == 1);
        t.Find("#fa-com").GetAttribute("data-valor").Should().StartWith("p:", "o profissional do livre vem escolhido");
        t.Find("#fa-dia").GetAttribute("value").Should().Be("12/11/2026", "e o dia do livre");
        t.Find($"{Fluxo} [data-acao=fluxo-principal]").HasAttribute("disabled").Should().BeFalse("o horário do livre já está escolhido: dá para seguir");
    }

    [Fact]
    public async Task O_endereco_dos_retornos_abre_o_guia_no_passo_2_com_paciente_profissional_e_dia()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var livia = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Single(p => p.Nome == "Dra. Lívia Moraes");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"recepcao/agenda?acao=agendar&paciente={helena.PacienteId}&profissional={livia.ProfissionalId}&dia=2026-11-16");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] #fa-com").Count == 1);
        t.Find($"{Fluxo} [data-resumo-do-fluxo]").TextContent.Should().Contain(helena.Nome, "o paciente vem do endereço");
        t.Find("#fa-com").GetAttribute("data-valor").Should().Be($"p:{livia.ProfissionalId}");
        t.Find("#fa-dia").GetAttribute("value").Should().Be("16/11/2026");
    }

    [Fact]
    public void Recepcao_do_dia_tem_Agendar_como_acao_principal_e_abre_o_mesmo_guia()
    {
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll(".pagina__cab [data-acao=agendar]").Count == 1);
        t.Find(".pagina__cab [data-acao=agendar]").ClassList.Should().Contain("botao--principal");
        t.FindAll(".pagina__cab [data-acao=encaixe]").Should().ContainSingle("ao lado de \"Encaixar paciente\"");
        NaFila(t, () => t.Find(".pagina__cab [data-acao=agendar]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='1'] #ep-busca").Count == 1);
    }

    [Fact]
    public void Prova_negativa_sem_a_permissao_de_agendar_o_botao_nao_aparece()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SemAgendar());
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        t.FindAll("[data-acao=agendar]").Should().BeEmpty("quem não agenda não vê o Agendar");
        t.FindAll(Fluxo).Should().BeEmpty();
    }
}
