using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Dominio;

public class TituloEMovimentoTests
{
    private static readonly Autor Camila = new(Guid.NewGuid(), "Camila Financeiro");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Guid Conta = Guid.NewGuid();

    private static Titulo Novo(NaturezaDoTitulo natureza = NaturezaDoTitulo.Receber, decimal valor = 1000m, Encargos? encargos = null, int parcelas = 1)
    {
        var valores = Dinheiro.Dividir(valor, parcelas);
        var lista = valores.Select((v, i) => new ParcelaPlanejada(v, new DateOnly(2026, 11, 10).AddMonths(i), new DateOnly(2026, 11, 10).AddMonths(i))).ToList();
        return Titulo.Criar(natureza, Guid.NewGuid(), "Conta de teste", null, Guid.NewGuid(), new DateOnly(2026, 11, 3), lista, null, encargos, OrigemDoTitulo.Manual, Camila, Agora);
    }

    private static DadosDaBaixa Baixa(Titulo t, decimal principal, decimal juros = 0, decimal multa = 0, decimal desconto = 0, DateOnly? novoVencimento = null, int parcela = 0) =>
        new(t.Parcelas[parcela].Id, Conta, new DateOnly(2026, 11, 12), principal, juros, multa, desconto, null, novoVencimento, null, Guid.NewGuid(), null);

    [Fact]
    public void Situacao_e_calculada_aberta_vencida_em_parte_quitada_cancelada()
    {
        var hoje = new DateOnly(2026, 11, 12);
        Parcela.CalcularSituacao(100, 0, hoje, false, hoje).Should().Be(SituacaoDaParcela.Aberta);
        Parcela.CalcularSituacao(100, 0, hoje.AddDays(-1), false, hoje).Should().Be(SituacaoDaParcela.Vencida);
        Parcela.CalcularSituacao(100, 40, hoje.AddDays(-1), false, hoje).Should().Be(SituacaoDaParcela.EmParte);
        Parcela.CalcularSituacao(100, 100, hoje.AddDays(-1), false, hoje).Should().Be(SituacaoDaParcela.Quitada);
        Parcela.CalcularSituacao(100, 0, hoje, true, hoje).Should().Be(SituacaoDaParcela.Cancelada);
    }

    [Fact]
    public void Baixa_parcial_deixa_o_saldo_na_mesma_parcela_e_aceita_novo_vencimento()
    {
        var t = Novo();
        var m = t.Baixar(Baixa(t, 400m, novoVencimento: new DateOnly(2026, 11, 30)), null, Camila, Agora);

        m.Valor.Should().Be(400m);
        m.Tipo.Should().Be(TipoDeMovimento.Recebimento);
        t.Parcelas[0].Saldo.Should().Be(600m);
        t.Parcelas[0].Vencimento.Should().Be(new DateOnly(2026, 11, 30));
        t.Parcelas[0].VencimentoOriginal.Should().Be(new DateOnly(2026, 11, 10));
        t.Parcelas[0].Situacao(false, new DateOnly(2026, 11, 12)).Should().Be(SituacaoDaParcela.EmParte);
    }

    [Fact]
    public void Baixa_acima_do_saldo_e_recusada_e_nao_mexe_na_parcela()
    {
        var t = Novo();
        var acao = () => t.Baixar(Baixa(t, 1000.01m), null, Camila, Agora);
        acao.Should().Throw<RegraVioladaException>().WithMessage("*passa do saldo*").Which.Campo.Should().Be("valor");
        t.Parcelas[0].ValorBaixado.Should().Be(0);
    }

    [Fact]
    public void Pagamento_com_juros_multa_e_desconto_sai_negativo_e_abate_so_o_principal()
    {
        var t = Novo(NaturezaDoTitulo.Pagar, 478.35m);
        var m = t.Baixar(Baixa(t, 478.35m, juros: 4.79m, multa: 9.57m, desconto: 1m), null, Camila, Agora);

        m.Valor.Should().Be(-(478.35m + 4.79m + 9.57m - 1m));
        m.Tipo.Should().Be(TipoDeMovimento.Pagamento);
        t.Parcelas[0].Saldo.Should().Be(0);
    }

    [Fact]
    public void Valor_com_mais_de_duas_casas_e_recusado()
    {
        var t = Novo();
        var acao = () => t.Baixar(Baixa(t, 10.005m), null, Camila, Agora);
        acao.Should().Throw<RegraVioladaException>().WithMessage("*duas casas*");
    }

    [Fact]
    public void Estorno_e_movimento_inverso_ligado_ao_original_e_devolve_o_saldo()
    {
        var t = Novo();
        var original = t.Baixar(Baixa(t, 1000m, juros: 5m), null, Camila, Agora);

        var estorno = t.EstornarBaixa(original, "Pix devolvido pelo banco", new DateOnly(2026, 11, 13), null, Camila, Agora);

        estorno.Valor.Should().Be(-1005m);
        estorno.ValorPrincipal.Should().Be(-1000m);
        estorno.Juros.Should().Be(-5m);
        estorno.EstornoDeId.Should().Be(original.Id);
        estorno.Tipo.Should().Be(TipoDeMovimento.Estorno);
        original.EstornadoPorId.Should().Be(estorno.Id);
        original.Vivo.Should().BeFalse();
        t.Parcelas[0].Saldo.Should().Be(1000m);
    }

    [Fact]
    public void Nao_se_estorna_duas_vezes_nem_estorno_nem_conciliado_nem_sem_motivo()
    {
        var t = Novo();
        var original = t.Baixar(Baixa(t, 500m), null, Camila, Agora);
        var semMotivo = () => t.EstornarBaixa(original, " ", new DateOnly(2026, 11, 12), null, Camila, Agora);
        semMotivo.Should().Throw<RegraVioladaException>().WithMessage("*motivo*");

        var estorno = t.EstornarBaixa(original, "Lançado em duplicidade", new DateOnly(2026, 11, 12), null, Camila, Agora);
        var deNovo = () => t.EstornarBaixa(original, "de novo", new DateOnly(2026, 11, 12), null, Camila, Agora);
        deNovo.Should().Throw<RegraVioladaException>().WithMessage("*já foi devolvido*");
        var doEstorno = () => estorno.Estornar("x", new DateOnly(2026, 11, 12), null, Camila, Agora);
        doEstorno.Should().Throw<RegraVioladaException>().WithMessage("*já é uma devolução*");

        var conciliado = t.Baixar(Baixa(t, 100m), null, Camila, Agora);
        conciliado.Conciliar(Guid.NewGuid(), Camila, Agora);
        var acao = () => t.EstornarBaixa(conciliado, "erro", new DateOnly(2026, 11, 12), null, Camila, Agora);
        acao.Should().Throw<RegraVioladaException>().WithMessage("*desfaça a conferência*");
    }

    [Fact]
    public void Titulo_com_pagamento_vivo_nao_se_cancela()
    {
        var t = Novo();
        t.Baixar(Baixa(t, 100m), null, Camila, Agora);
        var acao = () => t.Cancelar("Lançado errado", Camila, Agora);
        acao.Should().Throw<RegraVioladaException>().WithMessage("*devolva os pagamentos*");
    }

    [Fact]
    public void Alcada_bloqueia_pagamento_acima_do_limite_ate_o_gestor_aprovar()
    {
        var t = Novo(NaturezaDoTitulo.Pagar, 1500m);
        var gestor = new Autor(Guid.NewGuid(), "Renata Gestora");
        t.Parcelas[0].Aprovacao(NaturezaDoTitulo.Pagar, 1000m).Should().Be(SituacaoDaAprovacao.Aguardando);
        var acao = () => t.Baixar(Baixa(t, 1500m), 1000m, Camila, Agora);
        acao.Should().Throw<RegraVioladaException>().WithMessage("*aguarda a aprovação do gestor*");

        t.Parcelas[0].Aprovar(gestor, Agora);
        t.Baixar(Baixa(t, 1500m), 1000m, Camila, Agora).Valor.Should().Be(-1500m);
        Novo(NaturezaDoTitulo.Pagar, 999m).Parcelas[0].Aprovacao(NaturezaDoTitulo.Pagar, 1000m).Should().Be(SituacaoDaAprovacao.NaoExige);
        Novo(NaturezaDoTitulo.Receber, 5000m).Parcelas[0].Aprovacao(NaturezaDoTitulo.Receber, 1000m).Should().Be(SituacaoDaAprovacao.NaoExige);
    }

    [Fact]
    public void Encargos_de_atraso_multa_e_juros_por_dia_arredondados_cada_um()
    {
        var e = new Encargos(2m, 1m);
        var (multa, juros) = e.CalcularAtraso(478.35m, new DateOnly(2026, 11, 6), new DateOnly(2026, 11, 12));
        multa.Should().Be(9.57m);
        juros.Should().Be(Dinheiro.Arredondar(478.35m * 0.01m / 30m * 6));
        e.CalcularAtraso(478.35m, new DateOnly(2026, 11, 12), new DateOnly(2026, 11, 12)).Should().Be((0m, 0m));
    }

    [Fact]
    public void Transferencia_tem_duas_pernas_com_o_mesmo_identificador_e_soma_zero()
    {
        var (saida, entrada) = Movimento.Transferencia(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 11, 12), 250m, null, EspecieDeTransferencia.Sangria, null, null, Camila, Agora, null);
        (saida.Valor + entrada.Valor).Should().Be(0);
        saida.TransferenciaId.Should().Be(entrada.TransferenciaId!.Value);
        saida.Descricao.Should().Be("Sangria do caixa");
        var mesma = () => Movimento.Transferencia(Conta, Conta, new DateOnly(2026, 11, 12), 1m, null, EspecieDeTransferencia.Comum, null, null, Camila, Agora, null);
        mesma.Should().Throw<RegraVioladaException>();
    }
}

public class CaixaMesERecorrenciaTests
{
    private static readonly Autor Ana = new(Guid.NewGuid(), "Ana Recepção");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Caixa_com_diferenca_exige_justificativa_e_so_o_operador_fecha()
    {
        var sem = () => SessaoDeCaixa.Abrir(Guid.NewGuid(), Ana, 200m, 190m, null, new DateOnly(2026, 11, 12), Agora);
        sem.Should().Throw<RegraVioladaException>().WithMessage("*explique a diferença*");

        var s = SessaoDeCaixa.Abrir(Guid.NewGuid(), Ana, 200m, 200m, null, new DateOnly(2026, 11, 12), Agora);
        var outro = () => s.Fechar(300m, 300m, null, new Autor(Guid.NewGuid(), "Outra Pessoa"), Agora);
        outro.Should().Throw<RegraVioladaException>().WithMessage("*Este caixa é de Ana Recepção*");
        s.Fechar(300m, 295m, "Troco errado", Ana, Agora).Should().Be(-5m);
        s.Aberta.Should().BeFalse();
        var movimento = () => s.ConferirMovimento(Ana);
        movimento.Should().Throw<RegraVioladaException>().WithMessage("*fechado*");
    }

    [Fact]
    public void Mes_fechado_recusa_a_data_com_frase_que_diz_o_que_fazer()
    {
        var acao = () => GuardiaoDoPeriodo.Conferir(new DateOnly(2026, 10, 15), [(2026, 10)]);
        acao.Should().Throw<PeriodoFechadoException>()
            .WithMessage("Outubro de 2026 está fechado: não dá para lançar com data de 15/10/2026. Lance a correção como ajuste*reabrir outubro de 2026.");
        GuardiaoDoPeriodo.Conferir(new DateOnly(2026, 11, 1), [(2026, 10)]);
    }

    [Fact]
    public void Nao_se_fecha_mes_que_nao_terminou_e_reabrir_pede_motivo()
    {
        var antes = () => FechamentoDeMes.Fechar(2026, 11, new DateOnly(2026, 11, 30), Ana, Agora);
        antes.Should().Throw<RegraVioladaException>().WithMessage("Novembro de 2026 ainda não terminou*");
        var f = FechamentoDeMes.Fechar(2026, 10, new DateOnly(2026, 11, 1), Ana, Agora);
        var semMotivo = () => f.Reabrir("", Ana, Agora);
        semMotivo.Should().Throw<RegraVioladaException>().WithMessage("*motivo*");
        f.Reabrir("Nota do fornecedor chegou atrasada", Ana, Agora);
        f.Vigente.Should().BeFalse();
    }

    [Fact]
    public void Recorrencia_gera_competencias_com_dia_31_virando_fim_de_mes_e_chave_estavel()
    {
        var r = Recorrencia.Criar(NaturezaDoTitulo.Pagar, Guid.NewGuid(), "Aluguel", Guid.NewGuid(), 1850m, 31, 1, new DateOnly(2027, 1, 1), null, null, Ana, Agora);

        var competencias = r.CompetenciasAte(new DateOnly(2027, 3, 31)).ToList();

        competencias.Should().Equal(new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 1));
        r.VencimentoDa(new DateOnly(2027, 2, 1)).Should().Be(new DateOnly(2027, 2, 28));
        r.ChaveDa(new DateOnly(2027, 2, 1)).Should().Be($"recorrencia:{r.Id:N}:2027-02");
        var passado = () => r.Alterar("Aluguel", r.CategoriaId, 1900m, 10, null, new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 12));
        passado.Should().Throw<RegraVioladaException>().WithMessage("*mês atual para a frente*");
    }

    [Fact]
    public void Recorrencia_trimestral_com_fim_para_na_ultima_competencia()
    {
        var r = Recorrencia.Criar(NaturezaDoTitulo.Pagar, Guid.NewGuid(), "Contabilidade", Guid.NewGuid(), 600m, 10, 3, new DateOnly(2026, 11, 1), new DateOnly(2027, 5, 1), null, Ana, Agora);
        r.CompetenciasAte(new DateOnly(2028, 1, 1)).Should().Equal(new DateOnly(2026, 11, 1), new DateOnly(2027, 2, 1), new DateOnly(2027, 5, 1));
    }
}

public class ConciliacaoNoDominioTests
{
    [Fact]
    public void Chave_de_duplicidade_usa_o_identificador_do_banco_ou_a_impressao_com_a_ordem()
    {
        var d = new DateOnly(2026, 11, 10);
        var chaves = LinhaDoExtrato.ChavesDe(
        [
            (d, 50m, "PIX RECEBIDO", "FIT-1", null),
            (d, 50m, "PIX RECEBIDO", null, null),
            (d, 50m, "pix  recebido", null, null),
        ]);

        chaves[0].Should().Be("id:FIT-1");
        chaves[1].Should().StartWith("h:").And.EndWith(":1");
        chaves[2].Should().EndWith(":2", "duas linhas iguais no mesmo arquivo são duas linhas");
        LinhaDoExtrato.ChavesDe([(d, 50m, "PIX RECEBIDO", null, null)])[0].Should().Be(chaves[1], "reimportar o mesmo arquivo gera a mesma chave");
    }

    [Fact]
    public void Sugestao_exige_mesmo_valor_respeita_a_folga_e_explica_o_porque()
    {
        var d = new DateOnly(2026, 11, 11);
        var certo = new CandidatoAPar(Guid.NewGuid(), d.AddDays(1), 500m, "Recebimento · consulta", "Ana Teste Ferreira");
        var longe = new CandidatoAPar(Guid.NewGuid(), d.AddDays(5), 500m, "Outro", null);
        var outroValor = new CandidatoAPar(Guid.NewGuid(), d, 499.99m, "Outro", null);

        var s = SugestorDeConciliacao.Sugerir(500m, d, "PIX RECEBIDO ANA TESTE FERREIRA", [longe, outroValor, certo], 3);

        s.Should().ContainSingle();
        s[0].MovimentoId.Should().Be(certo.MovimentoId);
        s[0].Motivo.Should().Be("mesmo valor · lançado 1 dia depois · nome parecido");
    }

    [Fact]
    public void Regra_aprendida_serve_para_linha_parecida_ignorando_numeros_e_sentido_oposto_nao()
    {
        var r = RegraDeConciliacao.Aprender(Guid.NewGuid(), "TARIFA PACOTE SERVICOS 10/2026", -89.90m, Guid.NewGuid(), null, DateTimeOffset.UnixEpoch);
        r.Serve("Tarifa pacote serviços 11/2026", -89.90m).Should().BeTrue();
        r.Serve("TARIFA PACOTE SERVICOS 11/2026", 89.90m).Should().BeFalse();
        r.Serve("PIX RECEBIDO", -89.90m).Should().BeFalse();
    }
}

public class DiaEmBrasiliaTests
{
    [Fact]
    public void Onze_e_meia_da_noite_em_Brasilia_continua_no_mesmo_dia_mesmo_vindo_em_UTC()
    {
        var utc = new DateTimeOffset(2026, 11, 1, 2, 30, 0, TimeSpan.Zero);
        DiaEmBrasilia.De(utc).Should().Be(new DateOnly(2026, 10, 31));
        DiaEmBrasilia.De(new DateTimeOffset(2026, 10, 31, 23, 30, 0, TimeSpan.FromHours(-3))).Should().Be(new DateOnly(2026, 10, 31));
    }
}
