using Bunit;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v122 (dono, 17/12): o bloco da agenda mostra o atendimento gravado ("USG Transvaginal") embaixo do paciente, com o mesmo rótulo
/// da Recepção do dia, e o pop-out do horário traz o nome inteiro. Prévia: dados fictícios.
/// </summary>
public class AtendimentoNoBlocoDaAgendaTests : ContextoDasTelas
{
    private static readonly string[] SoANatureza = ["Consulta", "Exame", "Retorno", "Procedimento"];

    [Fact]
    public void O_bloco_mostra_o_nome_do_atendimento_embaixo_do_paciente()
    {
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll(".grade-agenda__bloco [data-atendimento-no-bloco]").Count > 0);

        var nomes = t.FindAll(".grade-agenda__bloco [data-atendimento-no-bloco]").Select(e => e.TextContent.Trim()).ToList();
        nomes.Should().OnlyContain(n => n.Length > 0, "o bloco nunca fica com a segunda linha vazia");
        nomes.Should().Contain(n => !SoANatureza.Contains(n), "o horário com tipo de atendimento mostra o nome do tipo, não só a natureza");
        t.Markup.Should().NotContain("@if", "nada de Razor colado em texto");
    }

    [Fact]
    public void O_bloco_curto_fica_so_com_hora_e_paciente()
    {
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll(".grade-agenda__bloco").Count > 0);

        t.FindAll(".grade-agenda__bloco[data-curto] [data-atendimento-no-bloco]").Should().BeEmpty("no horário de 15 ou 20 min só cabem a hora e o nome");
    }
}
