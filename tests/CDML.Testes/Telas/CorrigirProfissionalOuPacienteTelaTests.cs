using Bunit;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v118 (A1, "errei, e agora?"): na Recepção do dia, a linha de hoje tem "Corrigir profissional ou paciente". O pop-out vem com o
/// profissional e o paciente de agora já escolhidos; sem nada mudado não há prévia e o "Corrigir horário" fica travado. Sobre a prévia
/// (relógio às 10h de 12/11/2026), dados fictícios.
/// </summary>
public class CorrigirProfissionalOuPacienteTelaTests : ContextoDasTelas
{
    private IRenderedComponent<RecepcaoDoDia> AbrirACorrecao()
    {
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("tr[data-linha][data-situacao=agendado], tr[data-linha][data-situacao=confirmado]").Count > 0);
        NaFila(t, () => t.FindAll("tr[data-linha][data-situacao=agendado], tr[data-linha][data-situacao=confirmado]")[0].Click());
        Esperar(t, () => t.FindAll("[data-acao=corrigir-profissional-ou-paciente]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=corrigir-profissional-ou-paciente]").Click());
        Esperar(t, () => t.FindAll("[data-correcao-do-horario] #ch-motivo, [data-correcao-bloqueada]").Count > 0);
        return t;
    }

    [Fact]
    public void O_pop_out_vem_com_o_de_agora_e_sem_mudanca_o_Corrigir_fica_travado()
    {
        var t = AbrirACorrecao();
        t.FindAll("[data-correcao-bloqueada]").Should().BeEmpty("o horário de hoje, vivo, com a permissão, corrige");
        t.FindAll("#ch-profissional").Should().ContainSingle();
        t.FindAll("[data-paciente-escolhido]").Should().ContainSingle("o paciente de agora já vem escolhido: a pessoa só troca o que estava errado");
        t.FindAll("[data-previa-da-correcao]").Should().BeEmpty("sem nada mudado não há prévia");
        t.Find("[data-acao=confirmar-correcao]").HasAttribute("disabled").Should().BeTrue("prova negativa: sem mudança não se grava");
        t.Find("[data-acao=confirmar-correcao]").ClassList.Should().Contain("botao--principal");

        NaFila(t, () => t.FindAll("[data-correcao-do-horario] button").First(b => b.TextContent.Trim() == "Voltar").Click());
        Esperar(t, () => t.FindAll("[data-correcao-do-horario]").Count == 0);
    }

    [Fact]
    public void Trocar_o_paciente_abre_a_busca_e_o_motivo_fica_no_pe()
    {
        var t = AbrirACorrecao();
        NaFila(t, () => t.Find("[data-correcao-do-horario] [data-acao=trocar-paciente]").Click());
        Esperar(t, () => t.FindAll("[data-correcao-do-horario] [data-busca-paciente]").Count == 1);
        t.FindAll("[data-previa-da-correcao]").Should().BeEmpty("com o paciente ainda em busca, não há prévia");
        t.Find("[data-acao=confirmar-correcao]").HasAttribute("disabled").Should().BeTrue();
        t.FindAll("#ch-motivo").Should().ContainSingle();
    }
}
