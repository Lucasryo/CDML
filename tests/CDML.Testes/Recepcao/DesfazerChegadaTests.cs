using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// Desfazer a chegada registrada por engano (fluxo da chegada, onda 1, dono 26/11/2026): só "Chegou", sem chamada, até 5 minutos;
/// volta ao que era (Confirmado ou Agendado). A chegada sem horário não volta.
/// </summary>
public class DesfazerChegadaTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Autor Recepcao = new(Guid.NewGuid(), "Joana Recepção");

    private static Agendamento Chegou(bool confirmado = false)
    {
        var a = Agendamento.Marcar(Guid.NewGuid(), Guid.NewGuid(), Hoje, new TimeOnly(10, 30), 30, TipoDeAgendamento.Consulta, null, false, null, null, Recepcao, Agora.AddDays(-2));
        if (confirmado) a.Confirmar(Recepcao, Agora.AddDays(-1));
        a.RegistrarChegada(Hoje, Recepcao, Agora);
        return a;
    }

    [Fact]
    public void Dentro_dos_5_minutos_volta_a_agendado_e_esquece_a_chegada()
    {
        var a = Chegou();
        a.DesfazerChegada(Recepcao, Agora.AddMinutes(5));
        (a.Situacao, a.ChegouEm, a.ChegadaPorNome).Should().Be((SituacaoDoAgendamento.Agendado, (DateTimeOffset?)null, (string?)null));
        a.RegistrarChegada(Hoje, Recepcao, Agora.AddMinutes(6));
        a.Situacao.Should().Be(SituacaoDoAgendamento.Chegou, "desfeita, a chegada pode ser registrada de novo");
    }

    [Fact]
    public void Quem_tinha_confirmado_volta_a_confirmado()
    {
        var a = Chegou(confirmado: true);
        a.DesfazerChegada(Recepcao, Agora.AddMinutes(1));
        a.Situacao.Should().Be(SituacaoDoAgendamento.Confirmado);
    }

    [Fact]
    public void Depois_de_5_minutos_chamado_ou_em_atendimento_a_chegada_fica()
    {
        var tarde = Chegou();
        var depois = () => tarde.DesfazerChegada(Recepcao, Agora.AddMinutes(5).AddSeconds(1));
        depois.Should().Throw<RegraVioladaException>().Which.Message.Should().StartWith("Passaram 5 minutos: a chegada fica.");
        tarde.Situacao.Should().Be(SituacaoDoAgendamento.Chegou);

        var chamado = Chegou();
        chamado.Chamar(Guid.NewGuid(), Agora.AddMinutes(1));
        var chamar = () => chamado.DesfazerChegada(Recepcao, Agora.AddMinutes(2));
        chamar.Should().Throw<RegraVioladaException>().WithMessage("O paciente já foi chamado: a chegada fica.");

        var naSala = Chegou();
        naSala.IniciarAtendimento(Agora.AddMinutes(1));
        var iniciado = () => naSala.DesfazerChegada(Recepcao, Agora.AddMinutes(2));
        iniciado.Should().Throw<RegraVioladaException>().WithMessage("O atendimento já começou: a chegada fica.");

        var marcado = Agendamento.Marcar(Guid.NewGuid(), Guid.NewGuid(), Hoje, new TimeOnly(11, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, Recepcao, Agora);
        var semChegada = () => marcado.DesfazerChegada(Recepcao, Agora);
        semChegada.Should().Throw<RegraVioladaException>().WithMessage("Só se desfaz a chegada de quem está como chegou.");
    }

    [Fact]
    public void A_chegada_sem_horario_nao_se_desfaz()
    {
        var a = Agendamento.ChegadaSemHorario(Guid.NewGuid(), Guid.NewGuid(), Hoje, 20, TipoDeAgendamento.Consulta, null, CondicaoDePrioridade.Nenhuma, null, Recepcao, Agora);
        var desfazer = () => a.DesfazerChegada(Recepcao, Agora.AddMinutes(1));
        desfazer.Should().Throw<RegraVioladaException>().Which.Message.Should().Contain("cancele o atendimento");
    }
}
