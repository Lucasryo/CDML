using CDML.Aplicacao.Analise.Resumo;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Faturamento.Servicos;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Analise;

/// <summary>
/// v115, resumo do dia da gestão: as regras sem banco (comparecimento, custo da falta, consultas de hoje) e as duas linhas que entram em
/// "Precisa de você" do Início (glosa com prazo de recurso e repasses a fechar). O cenário no banco, com os números batendo com o RDO, o Radar e o painel, está em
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

    private static LinhaDeGlosa Glosa(int diasParaOPrazo, decimal glosado = 100m, bool enviado = false) =>
        new(Guid.NewGuid(), 1, SituacaoDaGuia.EmRecurso, Guid.NewGuid(), "Convênio Alfa", "Paciente Exemplo", Hoje.AddDays(-40), 300m, 200m, glosado, "motivo",
            Hoje.AddDays(-20), enviado ? null : Hoje.AddDays(diasParaOPrazo), enviado ? null : diasParaOPrazo, !enviado && diasParaOPrazo <= 5, null, null, null,
            enviado ? new RecursoNaLinha(EtapaDoRecurso.Enviado, "j", glosado, "Ana", DateTimeOffset.UnixEpoch, Hoje, null, null, null, null, null, null) : null);

    [Fact]
    public void Precisa_de_voce_ganha_uma_linha_das_glosas_com_prazo_vencendo_ou_vencido_a_mesma_conta_do_menu()
    {
        var linhas = new[] { Glosa(3, 120m), Glosa(-2, 80m), Glosa(20), Glosa(1, enviado: true) };
        var p = RegrasDasPendenciasDaGestao.DeGlosas(linhas)!;

        p.Tipo.Should().Be(TiposDePendencia.GlosasComPrazo);
        (p.Quantidade, p.Valor, p.Data, p.Acao).Should().Be((2, 200m, Hoje.AddDays(-2), "Recorrer"), "a de 20 dias e a já enviada (prazo cumprido) não pedem ação");
        p.Quantidade.Should().Be(FilaDeGlosas.Montar(linhas, Hoje).Resumo.PedemAcao, "o mesmo número do contador de Glosas no menu");
        (p.Titulo, p.Apoio).Should().Be(("Glosas com prazo de recurso", "O prazo mais perto vence em 15/11; 1 já venceu"));
    }

    [Fact]
    public void Glosa_so_com_prazo_vencido_diz_que_venceu_e_sem_glosa_perto_nao_ha_linha()
    {
        RegrasDasPendenciasDaGestao.DeGlosas([Glosa(-1)])!.Apoio.Should().Be("O prazo de recurso já venceu");
        RegrasDasPendenciasDaGestao.DeGlosas([Glosa(20), Glosa(2, enviado: true)]).Should().BeNull();
        RegrasDasPendenciasDaGestao.DeGlosas([]).Should().BeNull();
    }

    private static ResumoDosRepasses Repasses(decimal aFechar, int profissionais) =>
        new(2026, 10, aFechar + 500m, aFechar, profissionais, 0m, null, 0m, 0, 0, 0, []);

    [Fact]
    public void Precisa_de_voce_ganha_os_repasses_do_mes_que_acabou_com_valor_a_fechar()
    {
        var p = RegrasDasPendenciasDaGestao.DeRepasses(Repasses(1234.5m, 2))!;
        p.Tipo.Should().Be(TiposDePendencia.RepassesAFechar);
        (p.Quantidade, p.Valor, p.Data, p.Acao, p.Titulo, p.Apoio).Should()
            .Be((2, 1234.5m, new DateOnly(2026, 10, 31), "Fechar", "Repasses de outubro a fechar", "2 profissionais sem fechamento"));
        RegrasDasPendenciasDaGestao.DeRepasses(Repasses(0m, 0)).Should().BeNull("nada a fechar, nada pede ação");
    }

    [Fact]
    public void As_duas_linhas_novas_tem_tipo_conhecido_e_tela_que_resolve()
    {
        TiposDePendencia.Todos.Should().Contain([TiposDePendencia.GlosasComPrazo, TiposDePendencia.RepassesAFechar]);
        CDML.Web.Ligacoes.PainelSobreOMotor.Destino(TiposDePendencia.GlosasComPrazo).Endereco.Should().Be("faturamento/glosas");
        CDML.Web.Ligacoes.PainelSobreOMotor.Destino(TiposDePendencia.RepassesAFechar).Endereco.Should().Be("repasses?visao=mes", "a pendência é o mês que acabou: abre no Mês");
    }
}
