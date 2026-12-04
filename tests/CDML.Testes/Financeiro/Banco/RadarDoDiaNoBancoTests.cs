using CDML.Aplicacao.Analise.Radar;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// v111, Radar do dia no banco de verdade (dia fictício: quinta, 12/11/2026; consulta da profissional a R$ 350). O Radar lê as
/// mesmas leituras do RDO: os três números batem com ele; cada linha aparece para quem deve e não para quem está em dia.
/// </summary>
public class RadarDoDiaNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static async Task<Guid> PacienteAsync(AmbienteComBanco a, string nome, string cpf) =>
        (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente(nome, null, new DateOnly(1985, 5, 20), RecepcaoNoBancoTests.Cpf(cpf), SexoDoPaciente.Feminino,
            "(11) 90000-0002", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;

    private static async Task<ComprovanteDoBalcao> ReceberAsync(AmbienteComBanco a, Guid agendamento, decimal valor = 350m)
    {
        var r = await a.Servico<IServicoDoBalcao>().ReceberAsync(Pagamento(agendamento, new ParteInformada(FormaNoBalcao.Pix, valor)));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!;
    }

    private static async Task AtenderAsync(AmbienteComBanco a, Guid agendamento) =>
        (await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(agendamento)).Sucesso.Should().BeTrue();

    private static decimal? Numero(RelatorioPronto r, string rotulo) =>
        r.Numeros.Single(n => n.Rotulo == rotulo || n.Rotulo.StartsWith(rotulo + " (", StringComparison.Ordinal)).Valor is { } v
            ? Convert.ToDecimal(v, System.Globalization.CultureInfo.InvariantCulture) : null;

    [FatoComBanco]
    public async Task Dia_em_ordem_diz_que_esta_tudo_batendo_com_os_numeros_do_RDO()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await ReceberAsync(a, c.Agendamento);
        await AtenderAsync(a, c.Agendamento);

        a.Usuario.EntrarComoGestor();
        var radar = await a.Servico<IRadarDoDia>().DoDiaAsync(Hoje);

        radar.Achados.Should().BeEmpty();
        radar.Prova.Should().Be(new ProvaDoRadar(1, 1, 350m, 0m, 350m, 350m));
        radar.TudoBatendo.Should().BeTrue();
        radar.DiaFechado.Should().BeFalse();
        radar.Resumo.Should().Equal(
            "Hoje, até agora: 1 atendimento, R$ 350,00 faturado e R$ 350,00 recebido.",
            "Ainda não há 2 semanas com atendimento nas últimas 4 quintas-feiras para comparar.",
            "No mês, até este dia: 1 atendimento, R$ 350,00 faturado e R$ 350,00 recebido.",
            "Nada pede atenção.");

        // Os números batem entre telas: os do Radar são os do RDO do dia.
        var rdo = await a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Hoje, Hoje));
        (Numero(rdo, "Faturado"), Numero(rdo, "Recebido")).Should().Be((radar.DoDia.Faturado, radar.DoDia.Recebido));
    }

    [FatoComBanco]
    public async Task Dia_com_problemas_aponta_cada_um_com_o_porque_e_nao_aponta_quem_esta_em_dia()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var agenda = a.Servico<IServicoDaAgenda>();
        var atendimento = a.Servico<IServicoDoAtendimento>();

        // Em dia: pagou e foi atendido.
        await ReceberAsync(a, c.Agendamento);
        await AtenderAsync(a, c.Agendamento);

        // Bia: atendida, a conta ficou a receber.
        var bia = await PacienteAsync(a, "Bia Deve Exemplo", "111444777");
        var agBia = await AtendimentoAsync(a, c.Profissional, bia, 12);
        await AtenderAsync(a, agBia);

        // Caio: pagou ao marcar e faltou; o dinheiro ficou.
        var caio = await PacienteAsync(a, "Caio Faltou Exemplo", "222555888");
        var agCaio = (await agenda.MarcarAsync(new DadosDoAgendamento(caio, c.Profissional, Hoje, new TimeOnly(13, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        await ReceberAsync(a, agCaio);

        // Davi: faltou sem pagar; o motor cancela a conta prevista sozinho (não deve aparecer).
        var davi = await PacienteAsync(a, "Davi Faltou Sem Pagar", "333666999");
        var agDavi = (await agenda.MarcarAsync(new DadosDoAgendamento(davi, c.Profissional, Hoje, new TimeOnly(14, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        // A falta só se registra depois da hora marcada: o relógio vai a amanhã e volta (os dois faltaram hoje).
        a.Relogio.Hoje = Hoje.AddDays(1);
        (await atendimento.RegistrarFaltaAsync(agCaio)).Sucesso.Should().BeTrue();
        (await atendimento.RegistrarFaltaAsync(agDavi)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = Hoje;

        // Eva: dois horários no dia, os dois recebidos com o mesmo valor (pode ser cobrança em dobro).
        var eva = await PacienteAsync(a, "Eva Dobro Exemplo", "444777111");
        var agEva1 = await AtendimentoAsync(a, c.Profissional, eva, 15);
        var agEva2 = await AtendimentoAsync(a, c.Profissional, eva, 16);
        await ReceberAsync(a, agEva1);
        var segundo = await ReceberAsync(a, agEva2);

        a.Usuario.EntrarComoGestor();
        var radar = await a.Servico<IRadarDoDia>().DoDiaAsync(Hoje);
        (RegraDoRadar Regra, string Quem)[] esperado =
        [
            (RegraDoRadar.RecebidoSemAtendimento, "Caio Faltou Exemplo"),
            (RegraDoRadar.RecebimentoEmDobro, "Eva Dobro Exemplo"),
            (RegraDoRadar.SaiuSemPagar, "Bia Deve Exemplo"),
        ];
        radar.Achados.Select(x => (x.Regra, x.Quem)).Should().Equal(esperado);
        radar.Achados.Should().NotContain(x => x.Quem == "Paciente Exemplo Balcão" || x.Quem == "Davi Faltou Sem Pagar", "quem está em dia e quem o motor já acertou não aparecem");
        radar.Achados.Single(x => x.Regra == RegraDoRadar.RecebidoSemAtendimento).Valor.Should().Be(350m);
        radar.Achados.Single(x => x.Regra == RegraDoRadar.SaiuSemPagar).Endereco.Should().Be($"recepcao?dia=2026-11-12&ag={agBia}");
        radar.TudoBatendo.Should().BeFalse();
        radar.Resumo[^1].Should().Be("3 coisas pedem atenção.");
        radar.DoDia.Should().Be(new NumerosDoRadar(2, 700m, 1400m), "atendidos: o em dia e a Bia; recebido: 4 de R$ 350");
        radar.Prova.Bate.Should().BeTrue("as contas do dia fecham; o que pede atenção são as linhas");

        // Prova negativa: o segundo recebimento da Eva devolvido inteiro com motivo claro, e o dobro some; com motivo curto, vira estorno sem motivo claro.
        (await a.Servico<IServicoDoBalcao>().EstornarAsync(segundo.RecebimentoId, "erro")).Sucesso.Should().BeTrue();
        var depois = await a.Servico<IRadarDoDia>().DoDiaAsync(Hoje);
        depois.Achados.Should().NotContain(x => x.Regra == RegraDoRadar.RecebimentoEmDobro);
        depois.Achados.Should().ContainSingle(x => x.Regra == RegraDoRadar.EstornoSemMotivoClaro).Which.PorQue.Should().Contain("\"erro\"").And.Contain("menos de 10 letras");
        depois.DoDia.Recebido.Should().Be(1050m);
        depois.Prova.Should().Be(new ProvaDoRadar(2, 2, 1400m, 350m, 1050m, 1050m));
        var rdo = await a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Hoje, Hoje));
        (Numero(rdo, "Faturado"), Numero(rdo, "Recebido")).Should().Be((depois.DoDia.Faturado, depois.DoDia.Recebido));
    }

    [FatoComBanco]
    public async Task Quem_nao_ve_o_financeiro_nao_le_o_Radar()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var ler = () => a.Servico<IRadarDoDia>().DoDiaAsync(Hoje);
        await ler.Should().ThrowAsync<UnauthorizedAccessException>();
    }
}
