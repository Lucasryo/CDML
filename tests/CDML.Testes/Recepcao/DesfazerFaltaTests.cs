using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v110 (dono, 03/12/2026): desfazer a falta de quem chegou depois. Só de "Faltou", só no dia do horário; volta ao que era
/// (Confirmado, se tinha confirmado; senão, Agendado) e a falta sai. Dados fictícios.
/// </summary>
public class DesfazerFaltaTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Autor Recepcao = new(Guid.NewGuid(), "Joana Recepção");

    private static Agendamento Marcado(bool confirmado = false, DateOnly? dia = null)
    {
        var a = Agendamento.Marcar(Guid.NewGuid(), Guid.NewGuid(), dia ?? Hoje, new TimeOnly(9, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, Recepcao, Agora.AddDays(-2));
        if (confirmado) a.Confirmar(Recepcao, Agora.AddDays(-3));
        return a;
    }

    private static Agendamento Faltou(bool confirmado = false)
    {
        var a = Marcado(confirmado);
        a.RegistrarFalta(Recepcao, Agora, new DateTime(2026, 11, 12, 10, 0, 0));
        return a;
    }

    [Fact]
    public void Sem_confirmacao_volta_a_agendado_e_a_falta_sai()
    {
        var a = Faltou();
        a.DesfazerFalta(Recepcao, Hoje);
        (a.Situacao, a.FaltaEm, a.FaltaPorNome).Should().Be((SituacaoDoAgendamento.Agendado, (DateTimeOffset?)null, (string?)null));
        a.Ocupa.Should().BeTrue("o horário volta a ocupar a agenda");
        a.RegistrarChegada(Hoje, Recepcao, Agora.AddMinutes(1));
        a.Situacao.Should().Be(SituacaoDoAgendamento.Chegou, "desfeita a falta, a chegada se registra");
    }

    [Fact]
    public void Confirmado_volta_a_confirmado()
    {
        var a = Faltou(confirmado: true);
        a.DesfazerFalta(Recepcao, Hoje);
        a.Situacao.Should().Be(SituacaoDoAgendamento.Confirmado);
        a.ConfirmadoEm.Should().NotBeNull("a confirmação de antes fica");
    }

    [Fact]
    public void Recusa_quem_nao_faltou_e_o_dia_que_ja_passou()
    {
        var marcado = Marcado();
        marcado.Invoking(x => x.DesfazerFalta(Recepcao, Hoje)).Should().Throw<RegraVioladaException>().WithMessage("*só se desfaz a falta de quem está como faltou*");

        var chegou = Marcado();
        chegou.RegistrarChegada(Hoje, Recepcao, Agora);
        chegou.Invoking(x => x.DesfazerFalta(Recepcao, Hoje)).Should().Throw<RegraVioladaException>();
        chegou.Situacao.Should().Be(SituacaoDoAgendamento.Chegou);

        var cancelado = Marcado();
        cancelado.Cancelar("Paciente viajou", Recepcao, Agora);
        cancelado.Invoking(x => x.DesfazerFalta(Recepcao, Hoje)).Should().Throw<RegraVioladaException>();

        var ontem = Faltou();
        ontem.Invoking(x => x.DesfazerFalta(Recepcao, Hoje.AddDays(1))).Should().Throw<RegraVioladaException>().WithMessage("*no dia do horário*");
        (ontem.Situacao, ontem.FaltaEm).Should().Be((SituacaoDoAgendamento.Faltou, (DateTimeOffset?)Agora), "recusado, nada muda");
    }
}
