using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Portal;

/// <summary>A regra do pedido de agendamento do portal (dono, 22/11/2026), sem banco: reservar, responder, propor e expirar.</summary>
public class PedidoDeAgendamentoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 9, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateOnly Dia = new(2026, 11, 13);
    private static readonly Autor Joana = new(Guid.NewGuid(), "Joana Recepção");

    private static PedidoDeAgendamento Novo(int horas = 24) =>
        PedidoDeAgendamento.Criar(Guid.NewGuid(), Guid.NewGuid(), TipoDeAgendamento.Consulta, Dia, new TimeOnly(9, 0), 30, horas, "Portal do paciente", Agora);

    [Fact]
    public void O_pedido_nasce_pendente_e_reserva_o_horario_pelo_prazo()
    {
        var p = Novo();
        p.Situacao.Should().Be(SituacaoDoPedidoDoPortal.Pendente);
        p.ExpiraEm.Should().Be(Agora.AddHours(24));
        p.Fim.Should().Be(new TimeOnly(9, 30));
        p.Reserva(Agora)!.Value.Inicio.Should().Be(new TimeOnly(9, 0));
        p.Reserva(Agora.AddHours(24)).Should().BeNull("passado o prazo, nada fica reservado (mesmo antes de a tarefa gravar)");
        PedidoDeAgendamento.RotuloNoPortal(p.Situacao).Should().Be("Aguardando a clínica confirmar");
    }

    [Theory]
    [InlineData(0, 24)]
    [InlineData(200, 24)]
    [InlineData(2, 2)]
    public void Horas_de_reserva_fora_da_faixa_usam_o_padrao(int horas, int valem) => PedidoDeAgendamento.HorasValidas(horas).Should().Be(valem);

    [Fact]
    public void Aceitar_liga_ao_agendamento_e_nao_responde_duas_vezes()
    {
        var p = Novo();
        var ag = Guid.NewGuid();
        p.Aceitar(ag, Joana, Agora.AddHours(1));
        (p.Situacao, p.AgendamentoId, p.RespondidoPorNome).Should().Be((SituacaoDoPedidoDoPortal.Aceito, (Guid?)ag, "Joana Recepção"));
        p.Reserva(Agora.AddHours(1)).Should().BeNull("aceito, quem ocupa o horário é o agendamento");
        FluentActions.Invoking(() => p.Recusar("Sem vaga", Joana, Agora.AddHours(2))).Should().Throw<RegraVioladaException>().WithMessage("*já foi aceito*");
    }

    [Fact]
    public void Recusar_pede_o_motivo_curto_que_o_paciente_ve()
    {
        var p = Novo();
        FluentActions.Invoking(() => p.Recusar("  ", Joana, Agora)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
        FluentActions.Invoking(() => p.Recusar(new string('x', 201), Joana, Agora)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
        p.Recusar("A doutora não atende retorno neste dia", Joana, Agora);
        (p.Situacao, p.Motivo).Should().Be((SituacaoDoPedidoDoPortal.Recusado, "A doutora não atende retorno neste dia"));
    }

    [Fact]
    public void Propor_move_a_reserva_e_recomeca_o_prazo_para_o_paciente()
    {
        var p = Novo();
        var outro = Guid.NewGuid();
        FluentActions.Invoking(() => p.Propor(p.ProfissionalId, p.Tipo, p.Data, p.Inicio, 30, null, 24, Joana, Agora))
            .Should().Throw<RegraVioladaException>().WithMessage("*mesmo horário*");
        p.Propor(outro, TipoDeAgendamento.Consulta, Dia.AddDays(1), new TimeOnly(14, 0), 30, "Às 14h ela atende", 12, Joana, Agora.AddHours(2));
        p.Situacao.Should().Be(SituacaoDoPedidoDoPortal.Proposto);
        p.ExpiraEm.Should().Be(Agora.AddHours(14));
        p.Reserva(Agora.AddHours(3)).Should().Be((outro, Dia.AddDays(1), new TimeOnly(14, 0), new TimeOnly(14, 30)));
        p.AceitarProposta(Guid.NewGuid(), Agora.AddHours(4));
        p.Situacao.Should().Be(SituacaoDoPedidoDoPortal.Aceito);
    }

    [Fact]
    public void Expira_sozinho_depois_do_prazo_e_nada_mais_se_responde()
    {
        var p = Novo(horas: 2);
        p.Expirar(Agora.AddHours(1)).Should().BeFalse("ainda no prazo");
        FluentActions.Invoking(() => p.Aceitar(Guid.NewGuid(), Joana, Agora.AddHours(3))).Should().Throw<RegraVioladaException>().WithMessage("*expirou*");
        p.Expirar(Agora.AddHours(2)).Should().BeTrue();
        (p.Situacao, p.RespondidoPorNome).Should().Be((SituacaoDoPedidoDoPortal.Expirado, "Sistema"));
        p.Expirar(Agora.AddHours(3)).Should().BeFalse("expira uma vez só");
        PedidoDeAgendamento.RotuloNoPortal(p.Situacao).Should().Be("Expirou");
    }

    [Fact]
    public void A_reserva_vira_um_bloqueio_em_memoria_que_cobre_o_horario()
    {
        var b = BloqueioDaAgenda.DaReserva(Guid.NewGuid(), Guid.NewGuid(), Dia, new TimeOnly(9, 0), new TimeOnly(9, 30), "Pedido do portal · Ana", Agora);
        b.PedidoDoPortalId.Should().NotBeNull();
        b.Cobre(b.ProfissionalId!.Value, Dia, new TimeOnly(9, 0), new TimeOnly(9, 30)).Should().BeTrue();
        b.Cobre(b.ProfissionalId!.Value, Dia, new TimeOnly(9, 30), new TimeOnly(10, 0)).Should().BeFalse();
        FluentActions.Invoking(() => b.Remover(Joana, Agora)).Should().Throw<RegraVioladaException>().WithMessage("*responda ao pedido*");
    }

    [Fact]
    public void Os_tipos_do_portal_guardam_a_consulta_sempre()
    {
        TiposDoPortal.Liberados(0).Should().Equal(TipoDeAgendamento.Consulta);
        var soma = TiposDoPortal.Somar([TipoDeAgendamento.Retorno]);
        TiposDoPortal.Liberados(soma).Should().Equal(TipoDeAgendamento.Consulta, TipoDeAgendamento.Retorno);
    }
}
