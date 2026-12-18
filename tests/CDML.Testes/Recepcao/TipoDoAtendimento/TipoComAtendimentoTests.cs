using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v122 (revisão do Design, 17/12): o "Tipo" do pop-out do horário junta a natureza e o nome do atendimento, sem repetir a palavra
/// quando o nome já começa por ela. Dados fictícios.
/// </summary>
public class TipoComAtendimentoTests
{
    [Theory]
    [InlineData(TipoDeAgendamento.Exame, "USG Gestação inicial", "Exame · USG Gestação inicial")]
    [InlineData(TipoDeAgendamento.Consulta, "Consulta de Clínica Geral", "Consulta de Clínica Geral")]
    [InlineData(TipoDeAgendamento.Consulta, "consulta de retorno fictícia", "consulta de retorno fictícia")]
    [InlineData(TipoDeAgendamento.Exame, "Exame", "Exame")]
    [InlineData(TipoDeAgendamento.Consulta, "Consultório Fictício", "Consulta · Consultório Fictício")]
    [InlineData(TipoDeAgendamento.Exame, "  ", "Exame")]
    [InlineData(TipoDeAgendamento.Exame, null, "Exame")]
    public void Junta_a_natureza_e_o_nome_sem_repetir(TipoDeAgendamento tipo, string? atendimento, string esperado) =>
        RotulosDaRecepcao.TipoComAtendimento(Horario(tipo, atendimento)).Should().Be(esperado);

    private static AgendamentoNaTela Horario(TipoDeAgendamento tipo, string? atendimento) =>
        new AgendamentoNaTela(Guid.NewGuid(), Guid.NewGuid(), "Paciente Fictícia", null, Guid.NewGuid(), "Dra. Fictícia", new DateOnly(2026, 11, 18),
            new TimeOnly(10, 0), new TimeOnly(10, 30), tipo, null, null, false, SituacaoDoAgendamento.Agendado,
            null, null, null, null, GuiaDoAtendimento.NaoSeAplica, null, null, null, null, null, 0) with { Atendimento = atendimento };
}
