using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Dominio;

/// <summary>
/// O repasse do dia (docs/decisoes/financeiro-repasses.md, item 18) sem banco: o que entra no dia, o fechamento do dia e o estorno
/// dele. O cálculo é o MESMO do mês (MotorDoRepasseParticular.Calcular), só com o que entrou no dia. Dados inventados; hoje é 12/11/2026.
/// </summary>
public class RepasseDoDiaTests
{
    private static readonly Autor Renata = new(Guid.NewGuid(), "Renata Gestora");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Ontem = new(2026, 11, 11);
    private static readonly Guid Profissional = Guid.NewGuid();
    private static readonly Guid QuemRecebe = Guid.NewGuid();

    /// <summary>40% do líquido no particular (a regra da clínica popular).</summary>
    private static RegraDeRepasse Regra(decimal valor = 40m, TipoDeRepasse tipo = TipoDeRepasse.Percentual) =>
        RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(Profissional, null, null, null, tipo, valor, BaseDoRepasse.Recebido, new DateOnly(2026, 1, 1), OrigemDaRegra.Particular),
            Renata, Agora);

    /// <summary>Uma consulta particular atendida num dia e paga em outro (ou no mesmo), sem desconto.</summary>
    private static ProducaoParticular Particular(DateOnly atendido, DateOnly pago, decimal valor = 350m, string recibo = "2026-000001") =>
        new(Guid.NewGuid(), Guid.NewGuid(), recibo, "Paciente Fictício", atendido, pago, valor, 0m,
            [new ItemDaProducaoParticular("consulta", TipoDeAgendamento.Consulta, null, "Consulta", 1, valor)]);

    private static SessaoDePacoteNaProducao Sessao(DateOnly dia, decimal valor = 100m) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Paciente Fictício", dia, "Consultas · 3 sessões", null, TipoDeAgendamento.Consulta, valor);

    private static CalculoDeRepasse SoProducao(IReadOnlyList<LinhaDaProducao> linhas) => new([], []) { Producao = linhas };

    [Fact]
    public void FecharDia_grava_o_dia_o_ano_e_o_mes_do_dia_e_as_linhas_como_foram_calculadas()
    {
        var regra = Regra();
        var (linhas, deFora) = MotorDoRepasseParticular.CalcularDoDia(Profissional, [Particular(Ontem, Ontem)], [Sessao(Ontem)], [regra], Ontem);
        deFora.Should().BeEmpty();

        var f = FechamentoDeRepasse.FecharDia(Profissional, Ontem, SoProducao(linhas), QuemRecebe, Hoje, Renata, Agora);

        (f.Dia, f.EhDoDia, f.Ano, f.Mes).Should().Be(((DateOnly?)Ontem, true, 2026, 11));
        (f.ProfissionalId, f.ContraparteId, f.FechadoPorId, f.FechadoPorNome, f.FechadoEm).Should().Be((Profissional, QuemRecebe, Renata.Id, "Renata Gestora", Agora));
        f.Total.Should().Be(180m, "40% de R$ 350,00 da consulta e de R$ 100,00 da sessão");
        f.Itens.Should().BeEmpty("guia de convênio não entra no dia");
        f.Producao.Should().HaveCount(2).And.OnlyContain(i => i.FechamentoId == f.Id && i.EstornadoEm == null);
        // v121: o tipo de atendimento, a natureza e o "pela regra geral" só servem à conferência antes de fechar; não se gravam.
        f.Producao.Select(i => i.ComoLinha()).Should().BeEquivalentTo(linhas, o => o.Excluding(l => l.OQueFoiFeito).Excluding(l => l.Natureza).Excluding(l => l.PelaRegraGeral));
        f.Vigente.Should().BeTrue();
        f.TituloId.Should().Be(Guid.Empty, "a conta a pagar é ligada por quem grava, no mesmo salvamento");
    }

    [Fact]
    public void Fechamento_do_mes_continua_com_o_dia_nulo()
    {
        var (linhas, _) = MotorDoRepasseParticular.Calcular(Profissional, [Particular(new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 5))], [], [Regra()], new DateOnly(2026, 10, 31));

        var mes = FechamentoDeRepasse.Fechar(Profissional, 2026, 10, SoProducao(linhas), QuemRecebe, Hoje, Renata, Agora);

        (mes.Dia, mes.EhDoDia, mes.Ano, mes.Mes, mes.Total).Should().Be(((DateOnly?)null, false, 2026, 10, 140m));
    }

    [Fact]
    public void Recusa_dia_futuro_e_aceita_o_dia_de_hoje()
    {
        var amanha = Hoje.AddDays(1);
        var (linhas, _) = MotorDoRepasseParticular.CalcularDoDia(Profissional, [Particular(Hoje, Hoje)], [], [Regra()], Hoje);

        FechamentoDeRepasse.ImpedimentoDoDia(amanha, Hoje).Should().Be("O dia 13/11/2026 ainda não chegou: o repasse do dia fecha a partir do próprio dia.");
        FechamentoDeRepasse.ImpedimentoDoDia(Hoje, Hoje).Should().BeNull("o dia de hoje já pode ser fechado");
        FechamentoDeRepasse.ImpedimentoDoDia(Ontem, Hoje).Should().BeNull();

        var futuro = () => FechamentoDeRepasse.FecharDia(Profissional, amanha, SoProducao(linhas), QuemRecebe, Hoje, Renata, Agora);
        futuro.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("dia");

        var hoje = FechamentoDeRepasse.FecharDia(Profissional, Hoje, SoProducao(linhas), QuemRecebe, Hoje, Renata, Agora);
        (hoje.Dia, hoje.Total).Should().Be(((DateOnly?)Hoje, 140m));
    }

    [Fact]
    public void Recusa_sem_valor_sem_profissional_sem_quem_recebe_e_com_guia_de_convenio()
    {
        var (linhas, _) = MotorDoRepasseParticular.CalcularDoDia(Profissional, [Particular(Hoje, Hoje)], [], [Regra()], Hoje);
        var producao = SoProducao(linhas);

        var vazio = () => FechamentoDeRepasse.FecharDia(Profissional, Hoje, SoProducao([]), QuemRecebe, Hoje, Renata, Agora);
        vazio.Should().Throw<RegraVioladaException>().WithMessage("Não há valor de repasse a fechar neste dia.").Which.Campo.Should().Be("dia");

        // Só um abatimento (o estorno de um recebimento já repassado): o total é negativo e espera um dia com valor.
        var soAbate = SoProducao([MotorDoRepasseParticular.Abater(linhas[0], OrigemDaProducao.EstornoDoParticular, Hoje, "Recebimento estornado: teste")]);
        var negativo = () => FechamentoDeRepasse.FecharDia(Profissional, Hoje, soAbate, QuemRecebe, Hoje, Renata, Agora);
        negativo.Should().Throw<RegraVioladaException>().WithMessage("Não há valor de repasse a fechar neste dia.");

        var zero = SoProducao([.. linhas, MotorDoRepasseParticular.Abater(linhas[0], OrigemDaProducao.EstornoDoParticular, Hoje, "Recebimento estornado: teste")]);
        var nada = () => FechamentoDeRepasse.FecharDia(Profissional, Hoje, zero, QuemRecebe, Hoje, Renata, Agora);
        nada.Should().Throw<RegraVioladaException>().WithMessage("Não há valor de repasse a fechar neste dia.", "a linha e o abatimento se anulam");

        var semProfissional = () => FechamentoDeRepasse.FecharDia(Guid.Empty, Hoje, producao, QuemRecebe, Hoje, Renata, Agora);
        semProfissional.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("profissional");
        var semQuem = () => FechamentoDeRepasse.FecharDia(Profissional, Hoje, producao, Guid.Empty, Hoje, Renata, Agora);
        semQuem.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("contraparte");

        var guia = new LinhaDeRepasse(Guid.NewGuid(), 1, 1, "10101012", "Consulta em consultório", 1, Guid.NewGuid(), Hoje, BaseDoRepasse.Faturado, 150m, Guid.NewGuid(),
            TipoDeRepasse.Percentual, 60m, 90m);
        var comGuia = () => FechamentoDeRepasse.FecharDia(Profissional, Hoje, new CalculoDeRepasse([guia], []) { Producao = linhas }, QuemRecebe, Hoje, Renata, Agora);
        comGuia.Should().Throw<RegraVioladaException>().WithMessage("Guia de convênio não entra no repasse do dia: ela fecha no mês.");
    }

    [Fact]
    public void CalcularDoDia_so_pega_o_que_entrou_no_dia_pela_data_de_entrada()
    {
        var regra = Regra();
        var deOntem = Particular(Ontem, Ontem, 200m, "2026-000001");
        var atendidoOntemPagoHoje = Particular(Ontem, Hoje, 350m, "2026-000002");
        var pagoOntemAtendidoHoje = Particular(Hoje, Ontem, 300m, "2026-000003");
        var deHoje = Particular(Hoje, Hoje, 100m, "2026-000004");
        var deAmanha = Particular(Hoje.AddDays(1), Hoje, 500m, "2026-000005");
        ProducaoParticular[] producao = [deOntem, atendidoOntemPagoHoje, pagoOntemAtendidoHoje, deHoje, deAmanha];
        SessaoDePacoteNaProducao[] sessoes = [Sessao(Ontem, 90m), Sessao(Hoje, 100m)];

        MotorDoRepasseParticular.DataDeEntrada(atendidoOntemPagoHoje).Should().Be(Hoje, "entra no dia em que o dinheiro entrou");
        MotorDoRepasseParticular.DataDeEntrada(pagoOntemAtendidoHoje).Should().Be(Hoje, "pago antes, entra no dia do atendimento");

        var (hoje, foraHoje) = MotorDoRepasseParticular.CalcularDoDia(Profissional, producao, sessoes, [regra], Hoje);
        hoje.Where(l => l.Origem == OrigemDaProducao.Particular).Select(l => l.Detalhe).Should().BeEquivalentTo(
            ["Paciente Fictício · recibo 2026-000002", "Paciente Fictício · recibo 2026-000003", "Paciente Fictício · recibo 2026-000004"]);
        hoje.Where(l => l.Origem == OrigemDaProducao.SessaoDePacote).Select(l => l.ValorBase).Should().Equal(100m);
        hoje.Sum(l => l.Valor).Should().Be(340m, "40% de 350 + 300 + 100 + 100");
        foraHoje.Should().BeEmpty();

        var (ontem, _) = MotorDoRepasseParticular.CalcularDoDia(Profissional, producao, sessoes, [regra], Ontem);
        ontem.Select(l => (l.Origem, l.ValorBase)).Should().BeEquivalentTo([(OrigemDaProducao.Particular, 200m), (OrigemDaProducao.SessaoDePacote, 90m)],
            "o atendido ontem e pago hoje NÃO entra ontem");
        MotorDoRepasseParticular.CalcularDoDia(Profissional, producao, sessoes, [regra], Hoje.AddDays(1)).Linhas.Should().ContainSingle()
            .Which.ValorBase.Should().Be(500m, "pago hoje e atendido amanhã entra amanhã");
    }

    [Fact]
    public void CalcularDoDia_da_o_mesmo_valor_que_o_calculo_do_mes_para_as_mesmas_linhas()
    {
        // Regra de valor fixo e de percentual, com desconto, procedimento e complemento: tudo pelo mesmo motor.
        var percentual = Regra(40m);
        var fixo = RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(Profissional, null, "40304361", "Exame fictício", TipoDeRepasse.ValorFixo, 25m, BaseDoRepasse.Recebido,
            new DateOnly(2026, 1, 1), OrigemDaRegra.Particular), Renata, Agora);
        var agendamento = Guid.NewGuid();
        ProducaoParticular[] producao =
        [
            new(agendamento, Guid.NewGuid(), "2026-000010", "Paciente Fictício", Ontem, Hoje, 450m, 45m,
                [new ItemDaProducaoParticular("consulta", TipoDeAgendamento.Consulta, null, "Consulta", 1, 350m), new ItemDaProducaoParticular("exame", null, "40304361", "Exame fictício", 2, 100m)]),
            new(agendamento, Guid.NewGuid(), "2026-000011", "Paciente Fictício", Ontem, Hoje, 30m, 0m,
                [new ItemDaProducaoParticular("exame", null, "40304361", "Exame fictício", 1, 30m)], Complemento: true),
            Particular(Hoje, Hoje, 99.99m, "2026-000012"),
        ];
        SessaoDePacoteNaProducao[] sessoes = [Sessao(Hoje, 133.33m)];

        var (doDia, foraDoDia) = MotorDoRepasseParticular.CalcularDoDia(Profissional, producao, sessoes, [percentual, fixo], Hoje);
        var (doMes, foraDoMes) = MotorDoRepasseParticular.Calcular(Profissional, producao, sessoes, [percentual, fixo], new DateOnly(2026, 11, 30));

        doDia.Should().BeEquivalentTo(doMes, o => o.WithStrictOrdering(), "o dia é o mesmo cálculo do mês, só com o que entrou no dia");
        doDia.Sum(l => l.Valor).Should().Be(doMes.Sum(l => l.Valor));
        foraDoDia.Should().BeEquivalentTo(foraDoMes);
        doDia.Should().Contain(l => l.Regra == "valor fixo já contado no primeiro recibo do atendimento" && l.Valor == 0m, "o complemento não repete o valor fixo");
    }

    [Fact]
    public void CalcularDoDia_sem_regra_deixa_o_atendimento_de_fora_com_o_motivo()
    {
        var outro = Guid.NewGuid();
        var p = Particular(Hoje, Hoje);

        var (linhas, deFora) = MotorDoRepasseParticular.CalcularDoDia(outro, [p], [], [Regra()], Hoje);

        linhas.Should().BeEmpty("a regra é de outro profissional");
        deFora.Should().ContainSingle().Which.Should().BeEquivalentTo(new { p.AgendamentoId, Motivo = MotivoDoParticularDeFora.SemRegra, Valor = 350m, ItemSemRegra = "Consulta" });
        var fechar = () => FechamentoDeRepasse.FecharDia(outro, Hoje, SoProducao(linhas), QuemRecebe, Hoje, Renata, Agora);
        fechar.Should().Throw<RegraVioladaException>().WithMessage("Não há valor de repasse a fechar neste dia.");
    }

    [Fact]
    public void Estornar_o_fechamento_do_dia_guarda_quem_quando_e_por_que_com_a_frase_do_dia()
    {
        var (linhas, _) = MotorDoRepasseParticular.CalcularDoDia(Profissional, [Particular(Hoje, Hoje)], [Sessao(Hoje)], [Regra()], Hoje);
        var f = FechamentoDeRepasse.FecharDia(Profissional, Hoje, SoProducao(linhas), QuemRecebe, Hoje, Renata, Agora);

        var semMotivo = () => f.Estornar(" ", Renata, Agora);
        semMotivo.Should().Throw<RegraVioladaException>().WithMessage("Diga o motivo de reabrir o dia: fica na trilha, junto do fechamento.").Which.Campo.Should().Be("motivo");
        f.Vigente.Should().BeTrue("recusa não estorna");

        var quando = Agora.AddHours(2);
        f.Estornar("  Fechei antes do último paciente ", Renata, quando);

        (f.Vigente, f.EstornadoEm, f.EstornadoPorId, f.EstornadoPorNome, f.MotivoDoEstorno).Should().Be((false, quando, Renata.Id, "Renata Gestora", "Fechei antes do último paciente"));
        f.Producao.Should().HaveCount(2, "nada se apaga").And.OnlyContain(i => i.EstornadoEm == quando);
        (f.Total, f.Dia).Should().Be((180m, (DateOnly?)Hoje), "o estornado continua registrado como foi");
        var deNovo = () => f.Estornar("outra vez", Renata, Agora);
        deNovo.Should().Throw<RegraVioladaException>().WithMessage("Este dia já foi reaberto por Renata Gestora em 12/11/2026.").Which.Campo.Should().Be("fechamento");
    }
}
