using CDML.Aplicacao.Analise.Radar;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Analise;

/// <summary>
/// v111, Radar do dia: cada regra com o caso que aparece e o que NÃO aparece (prova negativa), os limiares de
/// <see cref="LimiaresDoRadar"/> na borda, e o texto do resumo. Sem banco; o cenário no banco está em RadarDoDiaNoBancoTests.
/// Dados fictícios.
/// </summary>
public class RadarDoDiaTests
{
    private static readonly DateOnly Dia = new(2026, 11, 12);   // quinta-feira

    private static HorarioNoRadar H(string paciente, SituacaoDoAgendamento situacao, bool convenio = false, bool semCobranca = false, bool guiaPendente = false,
        bool temConta = true, decimal contaAberta = 0m, decimal extraAberto = 0m, decimal recebido = 0m) =>
        new(Guid.NewGuid(), paciente, situacao, convenio, semCobranca, guiaPendente, temConta, contaAberta, extraAberto, recebido);

    private static FatosDoDia Fatos(IEnumerable<HorarioNoRadar>? horarios = null, IEnumerable<RecebimentoNoRadar>? recebimentos = null, IEnumerable<EstornoNoRadar>? estornos = null,
        IEnumerable<DiaComparado>? semanas = null, bool fechado = true) =>
        new(Dia, fechado, [.. horarios ?? []], [.. recebimentos ?? []], [.. estornos ?? []], [.. semanas ?? []]);

    private static IEnumerable<DiaComparado> Semanas(int atendidos, int faltas, decimal recebido = 1000m, int quantas = 4) =>
        Enumerable.Range(1, quantas).Select(n => new DiaComparado(Dia.AddDays(-7 * n), atendidos, faltas, recebido));

    [Fact]
    public void Atendido_sem_conta_aparece_e_pacote_retorno_sem_preco_convenio_ou_quem_pagou_nao()
    {
        var f = Fatos([
            H("Ana Exemplo", SituacaoDoAgendamento.Atendido, temConta: false),
            H("Bia Pacote", SituacaoDoAgendamento.Atendido, temConta: false, semCobranca: true),
            H("Caio Convênio", SituacaoDoAgendamento.Atendido, temConta: false, convenio: true),
            H("Davi Pagou", SituacaoDoAgendamento.Atendido, temConta: false, recebido: 200m),
            H("Eva Com Conta", SituacaoDoAgendamento.Atendido),
            H("Fábio Chegou", SituacaoDoAgendamento.Chegou, temConta: false),
        ]);
        var achados = RegrasDoRadar.AtendidoSemConta(f).ToList();
        achados.Select(a => a.Quem).Should().Equal("Ana Exemplo");
        achados[0].Endereco.Should().StartWith("recepcao?dia=2026-11-12&ag=");
    }

    [Fact]
    public void Recebido_de_quem_faltou_ou_cancelou_aparece_com_o_valor_e_de_quem_foi_atendido_nao()
    {
        var f = Fatos([
            H("Ana Faltou", SituacaoDoAgendamento.Faltou, recebido: 350m),
            H("Bia Cancelou", SituacaoDoAgendamento.Cancelado, recebido: 120m),
            H("Caio Faltou Sem Pagar", SituacaoDoAgendamento.Faltou),
            H("Davi Atendido", SituacaoDoAgendamento.Atendido, recebido: 350m),
        ]);
        var achados = RegrasDoRadar.RecebidoSemAtendimento(f).ToList();
        achados.Select(a => (a.Quem, a.Valor)).Should().Equal(("Ana Faltou", 350m), ("Bia Cancelou", 120m));
        achados[0].PorQue.Should().Be("Faltou e ficou com R$ 350,00 recebido. Devolva, ou remarque usando o que já foi pago.");
    }

    [Fact]
    public void Conta_de_quem_nao_veio_aparece_so_com_saldo_a_receber()
    {
        var f = Fatos([
            H("Ana Faltou", SituacaoDoAgendamento.Faltou, contaAberta: 200m, extraAberto: 50m),
            H("Bia Faltou Sem Conta", SituacaoDoAgendamento.Faltou, temConta: false),
            H("Caio Marcado", SituacaoDoAgendamento.Agendado, contaAberta: 200m),
        ]);
        RegrasDoRadar.ContaDeQuemNaoVeio(f).Select(a => (a.Quem, a.Valor)).Should().Equal(("Ana Faltou", 250m));
    }

    [Fact]
    public void Recebimento_em_dobro_e_o_mesmo_paciente_com_o_mesmo_valor_no_dia()
    {
        var ana = Guid.NewGuid();
        var bia = Guid.NewGuid();
        var f = Fatos(recebimentos: [
            new(Guid.NewGuid(), ana, Guid.NewGuid(), "Ana Exemplo", 350m, "000012"), new(Guid.NewGuid(), ana, Guid.NewGuid(), "Ana Exemplo", 350m, "000015"),
            new(Guid.NewGuid(), bia, Guid.NewGuid(), "Bia Exemplo", 350m, "000013"), new(Guid.NewGuid(), bia, Guid.NewGuid(), "Bia Exemplo", 80m, "000014"),
        ]);
        var achados = RegrasDoRadar.RecebimentoEmDobro(f).ToList();
        achados.Select(a => a.Quem).Should().Equal("Ana Exemplo");
        achados[0].PorQue.Should().Contain("2 recebimentos de R$ 350,00").And.Contain("000012 e 000015");

        // Prova negativa: o segundo comprovante devolvido inteiro (líquido zero) não é dobro.
        var semDobro = Fatos(recebimentos: [new(Guid.NewGuid(), ana, Guid.NewGuid(), "Ana Exemplo", 350m, "000012"), new(Guid.NewGuid(), ana, Guid.NewGuid(), "Ana Exemplo", 0m, "000015")]);
        RegrasDoRadar.RecebimentoEmDobro(semDobro).Should().BeEmpty();

        // Prova negativa: no MESMO horário, a consulta e o procedimento a mais de mesmo valor não são dobro.
        var horario = Guid.NewGuid();
        var consultaEExtra = Fatos(recebimentos: [new(Guid.NewGuid(), ana, horario, "Ana Exemplo", 200m, "000020"), new(Guid.NewGuid(), ana, horario, "Ana Exemplo", 200m, "000021")]);
        RegrasDoRadar.RecebimentoEmDobro(consultaEExtra).Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("  ", true)]
    [InlineData("erro", true)]
    [InlineData("123456789", true)]
    [InlineData("1234567890", false)]
    [InlineData("Pagou duas vezes", false)]
    public void Estorno_sem_motivo_claro_segue_o_limiar_de_letras(string? motivo, bool aparece)
    {
        var f = Fatos(estornos: [new("Devolução do comprovante 000012", "Ana Exemplo", 100m, motivo, "Joana Recepção")]);
        RegrasDoRadar.EstornoSemMotivoClaro(f).Any().Should().Be(aparece);
        LimiaresDoRadar.LetrasDoMotivoClaro.Should().Be(10, "os casos acima estão na borda deste limiar");
    }

    [Fact]
    public void Extra_nao_recebido_saiu_sem_pagar_e_convenio_sem_guia()
    {
        var f = Fatos([
            H("Ana Extra", SituacaoDoAgendamento.Atendido, extraAberto: 90m),
            H("Bia Deve", SituacaoDoAgendamento.Atendido, contaAberta: 350m),
            H("Caio Sem Guia", SituacaoDoAgendamento.Atendido, convenio: true, guiaPendente: true, temConta: false),
            H("Davi Com Guia", SituacaoDoAgendamento.Atendido, convenio: true, temConta: false),
            H("Eva Em Atendimento", SituacaoDoAgendamento.EmAtendimento, contaAberta: 350m, extraAberto: 90m),
        ]);
        RegrasDoRadar.ExtraNaoRecebido(f).Select(a => a.Quem).Should().Equal("Ana Extra");
        RegrasDoRadar.SaiuSemPagar(f).Select(a => a.Quem).Should().Equal("Bia Deve");
        RegrasDoRadar.ConvenioSemGuia(f).Select(a => a.Quem).Should().Equal("Caio Sem Guia");
        RegrasDoRadar.ConvenioSemGuia(f).Single().Endereco.Should().Be("faturamento/atendimentos-sem-guia");
    }

    [Fact]
    public void Faltas_acima_do_normal_so_no_dia_fechado_com_faltas_minimas_e_pontos_acima_da_media()
    {
        // Média: 1 falta em 10 resolvidos = 10%. O dia: 3 faltas em 10 = 30% (20 pontos acima; o corte é 15).
        static IEnumerable<HorarioNoRadar> DiaCom(int faltas, int atendidos) =>
            Enumerable.Range(0, faltas).Select(n => H($"Faltou {n}", SituacaoDoAgendamento.Faltou, temConta: false))
                .Concat(Enumerable.Range(0, atendidos).Select(n => H($"Atendido {n}", SituacaoDoAgendamento.Atendido)));
        var semanas = Semanas(atendidos: 9, faltas: 1).ToList();

        var achado = RegrasDoRadar.FaltasAcimaDoNormal(Fatos(DiaCom(3, 7), semanas: semanas)).Single();
        achado.PorQue.Should().StartWith("3 faltas, 30% dos horários resolvidos. A média das últimas 4 semanas no mesmo dia da semana é 10%.");

        RegrasDoRadar.FaltasAcimaDoNormal(Fatos(DiaCom(3, 7), semanas: semanas, fechado: false)).Should().BeEmpty("hoje ainda não acabou");
        RegrasDoRadar.FaltasAcimaDoNormal(Fatos(DiaCom(2, 3), semanas: semanas)).Should().BeEmpty("2 faltas é menos que o mínimo, mesmo com 40%");
        RegrasDoRadar.FaltasAcimaDoNormal(Fatos(DiaCom(3, 10), semanas: semanas)).Should().BeEmpty("23,1% está a 13,1 pontos da média: abaixo do corte");
        RegrasDoRadar.FaltasAcimaDoNormal(Fatos(DiaCom(3, 7), semanas: semanas.Take(1))).Should().BeEmpty("com uma semana só não há média");
    }

    [Fact]
    public void Movimento_abaixo_do_normal_so_no_dia_fechado_e_a_partir_do_corte()
    {
        static IEnumerable<HorarioNoRadar> Atendidos(int n) => Enumerable.Range(0, n).Select(i => H($"Atendido {i}", SituacaoDoAgendamento.Atendido));
        var semanas = Semanas(atendidos: 10, faltas: 0).ToList();

        RegrasDoRadar.MovimentoAbaixoDoNormal(Fatos(Atendidos(7), semanas: semanas)).Single().PorQue.Should().StartWith("7 atendimentos, 30% abaixo da média de 10");
        RegrasDoRadar.MovimentoAbaixoDoNormal(Fatos(Atendidos(8), semanas: semanas)).Should().BeEmpty("20% de queda fica abaixo do corte de 30%");
        RegrasDoRadar.MovimentoAbaixoDoNormal(Fatos(Atendidos(7), semanas: semanas, fechado: false)).Should().BeEmpty("hoje ainda não acabou");
        RegrasDoRadar.MovimentoAbaixoDoNormal(Fatos(Atendidos(1), semanas: Semanas(4, 0))).Should().BeEmpty("clínica pequena (média abaixo de 5) não recebe o aviso");
    }

    [Fact]
    public void A_media_so_conta_as_semanas_com_movimento()
    {
        var media = RegrasDoRadar.Media([new(Dia.AddDays(-7), 10, 2, 1000m), new(Dia.AddDays(-14), 0, 0, 0m), new(Dia.AddDays(-21), 6, 2, 500m), new(Dia.AddDays(-28), 0, 0, 0m)]);
        media.Should().Be(new MediaDoRadar(2, 8m, 750m, 20m));
        RegrasDoRadar.Media([new(Dia.AddDays(-7), 10, 2, 1000m)]).Should().BeNull();
    }

    [Fact]
    public void O_resumo_diz_o_dia_a_comparacao_o_mes_e_quantas_coisas_pedem_atencao()
    {
        var frases = ResumoDoRadar.Frases(Dia, true, new NumerosDoRadar(26, 5200m, 4810.5m), new NumerosDoRadar(210, 41000m, 39500m), new MediaDoRadar(4, 20m, 5000m, 8m), 3);
        frases.Should().Equal(
            "Quinta-feira, 12/11: 26 atendimentos, R$ 5.200,00 faturado e R$ 4.810,50 recebido.",
            "Nas últimas 4 quintas-feiras com atendimento, a média foi de 20 atendimentos e R$ 5.000,00 recebido por dia: este dia ficou 30% acima em atendimentos e 4% abaixo no recebido.",
            "No mês, até este dia: 210 atendimentos, R$ 41.000,00 faturado e R$ 39.500,00 recebido.",
            "3 coisas pedem atenção.");

        var hoje = ResumoDoRadar.Frases(Dia, false, new NumerosDoRadar(1, 350m, 350m), new NumerosDoRadar(1, 350m, 350m), null, 0);
        hoje.Should().Equal(
            "Hoje, até agora: 1 atendimento, R$ 350,00 faturado e R$ 350,00 recebido.",
            "Ainda não há 2 semanas com atendimento nas últimas 4 quintas-feiras para comparar.",
            "No mês, até este dia: 1 atendimento, R$ 350,00 faturado e R$ 350,00 recebido.",
            "Nada pede atenção.");
        ResumoDoRadar.Frases(new DateOnly(2026, 11, 14), true, new NumerosDoRadar(0, 0m, 0m), new NumerosDoRadar(0, 0m, 0m), null, 1)[0]
            .Should().Be("Sábado, 14/11: nenhum atendimento, R$ 0,00 faturado e R$ 0,00 recebido.");
        ResumoDoRadar.DiasDaSemana(new DateOnly(2026, 11, 14)).Should().Be("sábados");
    }

    [Fact]
    public void A_prova_bate_so_com_as_tres_contas_fechadas_e_tudo_batendo_pede_tambem_nenhum_achado()
    {
        var prova = new ProvaDoRadar(5, 5, 1400m, 350m, 1050m, 1050m);
        prova.Bate.Should().BeTrue();
        (prova with { ComConta = 4 }).Bate.Should().BeFalse();
        (prova with { Recebido = 1000m, SomaDasFormas = 1000m }).Bate.Should().BeFalse("1.400 − 350 não dá 1.000");
        (prova with { SomaDasFormas = 900m }).Bate.Should().BeFalse();

        var numeros = new NumerosDoRadar(5, 1750m, 1050m);
        new RadarDoDia(Dia, true, numeros, numeros, null, [], [], prova).TudoBatendo.Should().BeTrue();
        new RadarDoDia(Dia, true, numeros, numeros, null, [], [new(RegraDoRadar.SaiuSemPagar, "Ana Exemplo", "…", 1m, "Receber", "recepcao")], prova).TudoBatendo.Should().BeFalse();
    }

    [Fact]
    public void Cada_regra_tem_nome_na_tela_e_a_lista_junta_todas()
    {
        Enum.GetValues<RegraDoRadar>().Select(RegrasDoRadar.Nome).Should().OnlyHaveUniqueItems().And.NotContain(string.Empty);
        var f = Fatos([H("Ana Faltou", SituacaoDoAgendamento.Faltou, recebido: 350m, contaAberta: 10m), H("Bia Deve", SituacaoDoAgendamento.Atendido, contaAberta: 350m)]);
        RegrasDoRadar.Achar(f).Select(a => a.Regra).Should().Equal(RegraDoRadar.RecebidoSemAtendimento, RegraDoRadar.ContaDeQuemNaoVeio, RegraDoRadar.SaiuSemPagar);
        RegrasDoRadar.Achar(Fatos([H("Eva Em Dia", SituacaoDoAgendamento.Atendido)])).Should().BeEmpty();
    }
}
