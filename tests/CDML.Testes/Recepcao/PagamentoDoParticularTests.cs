using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>O particular paga ao marcar ou na chegada, nunca depois (dono, 19/11/2026); o que sobra é pendência na saída.</summary>
public class PagamentoDoParticularTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 19);

    [Theory]
    [InlineData(SituacaoDoAgendamento.Agendado, 3, MomentoDoPagamento.AoMarcar)]
    [InlineData(SituacaoDoAgendamento.Confirmado, 1, MomentoDoPagamento.AoMarcar)]
    [InlineData(SituacaoDoAgendamento.Agendado, 0, MomentoDoPagamento.NaChegada)]
    [InlineData(SituacaoDoAgendamento.Chegou, 0, MomentoDoPagamento.NaChegada)]
    [InlineData(SituacaoDoAgendamento.EmAtendimento, 0, MomentoDoPagamento.PendenteNaSaida)]
    [InlineData(SituacaoDoAgendamento.Atendido, 0, MomentoDoPagamento.PendenteNaSaida)]
    public void Momento_do_pagamento(SituacaoDoAgendamento situacao, int dias, MomentoDoPagamento esperado)
    {
        RegraDoPagamentoDoParticular.Momento(situacao, Hoje.AddDays(dias), Hoje).Should().Be(esperado);
        RegraDoPagamentoDoParticular.Impedimento(situacao, Hoje.AddDays(dias), Hoje).Should().BeNull();
    }

    [Theory]
    [InlineData(SituacaoDoAgendamento.Faltou, 0, "cancelado ou com falta")]
    [InlineData(SituacaoDoAgendamento.Cancelado, 2, "cancelado ou com falta")]
    [InlineData(SituacaoDoAgendamento.Agendado, -1, "já passou")]
    [InlineData(SituacaoDoAgendamento.Atendido, -2, "já passou")]
    public void Nao_recebe_no_balcao(SituacaoDoAgendamento situacao, int dias, string motivo)
    {
        RegraDoPagamentoDoParticular.Momento(situacao, Hoje.AddDays(dias), Hoje).Should().BeNull();
        RegraDoPagamentoDoParticular.Impedimento(situacao, Hoje.AddDays(dias), Hoje).Should().Contain(motivo);
    }
}
