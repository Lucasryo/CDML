using CDML.Aplicacao.Analise.Radar;
using CDML.Aplicacao.Analise.Resumo;
using CDML.Aplicacao.Faturamento;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Analise;

/// <summary>
/// v115, resumo do dia da gestão: as regras sem banco (comparecimento, custo da falta, consultas de hoje e o que pede atenção, com o
/// limite de cinco e o link de cada linha). O cenário no banco, com os números batendo com o RDO, o Radar e o painel, está em
/// ResumoDaGestaoNoBancoTests. Dados fictícios.
/// </summary>
public class ResumoDaGestaoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);   // quinta-feira

    [Theory]
    [InlineData(9, 1, 90.0)]
    [InlineData(2, 1, 66.7)]
    [InlineData(1, 0, 100.0)]
    [InlineData(0, 3, 0.0)]
    public void Comparecimento_e_atendidos_sobre_atendidos_mais_faltas_com_uma_casa(int atendidos, int faltas, double esperado) =>
        new Comparecimento(atendidos, faltas).Percentual.Should().Be((decimal)esperado);

    [Fact]
    public void Sem_atendido_nem_falta_o_comparecimento_fica_vazio_e_nao_vira_zero_nem_cem() =>
        Comparecimento.Nenhum.Percentual.Should().BeNull();

    [Theory]
    [InlineData(350.0, 0.0, 350.0)]     // faltou sem pagar: o preço inteiro deixou de entrar
    [InlineData(350.0, 350.0, 0.0)]     // pagou ao marcar e o valor ficou: não custou nada
    [InlineData(350.0, 100.0, 250.0)]   // sinal pago: deixou de entrar o resto
    [InlineData(350.0, 400.0, 0.0)]     // pago acima do preço (desconto depois): nunca negativo
    public void Custo_da_falta_e_o_preco_menos_o_ja_pago(double preco, double pago, double esperado) =>
        RegrasDoResumo.CustoDaFalta((decimal)preco, (decimal)pago).Should().Be((decimal)esperado);

    [Fact]
    public void Falta_sem_preco_fica_fora_do_valor_e_e_contada_a_parte()
    {
        RegrasDoResumo.CustoDaFalta(null, 0m).Should().BeNull("sem preço na tabela, nunca um número inventado");
        RegrasDoResumo.Somar([(350m, 0m), (350m, 350m), (null, 0m), (200m, 50m)])
            .Should().Be(new CustoDasFaltas(4, 500m, 1, 1));
        RegrasDoResumo.Somar([]).Should().Be(CustoDasFaltas.Nenhum);
    }

    [Fact]
    public void Consultas_de_hoje_contam_cada_situacao_e_o_cancelado_fica_de_fora()
    {
        var c = RegrasDoResumo.Consultas([SituacaoDoAgendamento.Agendado, SituacaoDoAgendamento.Confirmado, SituacaoDoAgendamento.Chegou,
            SituacaoDoAgendamento.EmAtendimento, SituacaoDoAgendamento.Atendido, SituacaoDoAgendamento.Faltou, SituacaoDoAgendamento.Cancelado]);
        c.Should().Be(new ConsultasDeHoje(Marcadas: 6, Confirmadas: 4, Chegaram: 3, Atendidas: 1, Faltas: 1));
    }

    [Fact]
    public void Quando_diz_hoje_ontem_ou_o_dia_da_semana()
    {
        RegrasDoResumo.Quando(Hoje, Hoje).Should().Be("hoje");
        RegrasDoResumo.Quando(Hoje.AddDays(-1), Hoje).Should().Be("ontem");
        RegrasDoResumo.Quando(Hoje.AddDays(-2), Hoje).Should().Be("terça, 10/11");
    }

    private static AchadoDoRadar Achado(RegraDoRadar regra, string quem, decimal? valor = null) =>
        new(regra, quem, "por quê", valor, "Abrir o atendimento", $"recepcao?ag={quem}");

    private static RadarDoDia Radar(DateOnly dia, params AchadoDoRadar[] achados) =>
        new(dia, dia < Hoje, new NumerosDoRadar(0, 0m, 0m), new NumerosDoRadar(0, 0m, 0m), null, [], achados, new ProvaDoRadar(0, 0, 0m, 0m, 0m, 0m));

    private static LinhaDeGlosa Glosa(int diasParaOPrazo, decimal glosado = 100m, bool enviado = false) =>
        new(Guid.NewGuid(), 1, SituacaoDaGuia.EmRecurso, Guid.NewGuid(), "Convênio Alfa", "Paciente Exemplo", Hoje.AddDays(-40), 300m, 200m, glosado, "motivo",
            Hoje.AddDays(-20), enviado ? null : Hoje.AddDays(diasParaOPrazo), enviado ? null : diasParaOPrazo, !enviado && diasParaOPrazo <= 5, null, null, null,
            enviado ? new RecursoNaLinha(EtapaDoRecurso.Enviado, "j", glosado, "Ana", DateTimeOffset.UnixEpoch, Hoje, null, null, null, null, null, null) : null);

    private static FilaDeGlosasERecursos Fila(params LinhaDeGlosa[] linhas) => new(linhas, new ResumoDasGlosas(0m, 0, 0m, 0, 0, 0, 0, 0, 0m, 0, 0));

    [Fact]
    public void Pede_atencao_poe_a_glosa_com_prazo_perto_primeiro_e_depois_o_Radar_de_hoje_e_do_ultimo_dia_uma_linha_por_regra()
    {
        var ontem = Hoje.AddDays(-1);
        var (itens, deFora) = RegrasDoResumo.Atencao(Hoje, Fila(Glosa(3, 120m), Glosa(-2, 80m), Glosa(20), Glosa(1, enviado: true)),
            [Radar(Hoje, Achado(RegraDoRadar.RecebidoSemAtendimento, "Caio", 350m), Achado(RegraDoRadar.SaiuSemPagar, "Bia", 200m), Achado(RegraDoRadar.SaiuSemPagar, "Eva", 150m)),
             Radar(ontem, Achado(RegraDoRadar.FaltasAcimaDoNormal, "O dia inteiro"))], radarLigado: true);

        itens.Select(i => (i.Chave, i.Quantidade, i.Valor)).Should().Equal(
            ("glosas", 2, 200m),                          // a de 20 dias e a já enviada (prazo cumprido) não pedem ação
            ("radar-2-2026-11-12", 1, 350m),
            ("radar-7-2026-11-12", 2, 350m),
            ("radar-9-2026-11-11", 1, (decimal?)null));
        deFora.Should().Be(0);
        itens[0].Apoio.Should().Be("o prazo mais perto é 15/11; 1 já venceu");
        itens[0].Endereco.Should().Be("faturamento/glosas");
        itens[1].Should().Match<ItemDeAtencao>(i => i.Apoio == "Caio · hoje" && i.Endereco == "recepcao?ag=Caio" && i.Acao == "Abrir o atendimento",
            "uma pessoa: a linha leva à tela do achado");
        itens[2].Should().Match<ItemDeAtencao>(i => i.Apoio == "2 casos · hoje" && i.Endereco == "radar-do-dia?dia=2026-11-12" && i.Acao == "Ver no Radar",
            "várias: a linha leva ao Radar daquele dia");
        itens[3].Apoio.Should().Be("O dia inteiro · ontem");
    }

    [Fact]
    public void Pede_atencao_mostra_no_maximo_cinco_e_conta_o_resto_e_sem_Radar_leva_a_tela_do_primeiro_achado()
    {
        var regras = new[] { RegraDoRadar.RecebidoSemAtendimento, RegraDoRadar.RecebimentoEmDobro, RegraDoRadar.EstornoSemMotivoClaro, RegraDoRadar.AtendidoSemConta,
            RegraDoRadar.ContaDeQuemNaoVeio, RegraDoRadar.ExtraNaoRecebido, RegraDoRadar.SaiuSemPagar };
        var achados = regras.SelectMany(r => new[] { Achado(r, "A"), Achado(r, "B") }).ToArray();
        var (itens, deFora) = RegrasDoResumo.Atencao(Hoje, null, [Radar(Hoje, achados)], radarLigado: false);

        itens.Should().HaveCount(RegrasDoResumo.MaximoDeItensDeAtencao);
        deFora.Should().Be(2);
        itens.Should().OnlyContain(i => i.Endereco == "recepcao?ag=A" && i.Acao == "Abrir o atendimento", "com o Radar desligado, nenhum link para ele");
    }

    [Fact]
    public void Nada_no_Radar_nem_nas_glosas_e_nada_pede_atencao()
    {
        var (itens, deFora) = RegrasDoResumo.Atencao(Hoje, Fila(Glosa(20)), [Radar(Hoje)], radarLigado: true);
        (itens.Count, deFora).Should().Be((0, 0));
    }

    [Fact]
    public void Glosas_com_prazo_contam_so_as_da_vez_da_clinica_com_prazo_de_hoje_em_diante()
    {
        RegrasDoResumo.GlosasComPrazo([Glosa(0, 50m), Glosa(5, 70m), Glosa(6, 30m), Glosa(-1, 999m), Glosa(2, 10m, enviado: true)])
            .Should().Be(new GlosasComPrazo(Guias: 3, Valor: 150m, Vencendo: 2, ProximoPrazo: Hoje));
    }
}
