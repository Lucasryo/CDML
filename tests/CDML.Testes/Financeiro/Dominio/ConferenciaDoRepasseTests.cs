using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Repasses;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Dominio;

/// <summary>
/// A conferência antes de fechar o repasse (issue #10), sem banco: cada bloqueio e cada aviso, em frase simples, e a ordem
/// (bloqueio primeiro). Dados inventados.
/// </summary>
public class ConferenciaDoRepasseTests
{
    private static readonly DateOnly Dia = new(2026, 11, 10);

    private static LinhaDaProducao Linha(decimal pago, decimal repasse, string paciente = "Paciente Fictício A", Guid? atendimento = null,
        string procedimento = "Consulta", string regra = "40% do particular", OrigemDaProducao origem = OrigemDaProducao.Particular) =>
        new(origem, Guid.NewGuid().ToString(), atendimento ?? Guid.NewGuid(), Dia, procedimento, $"{paciente} · recibo 1", 1, pago, Guid.NewGuid(),
            TipoDeRepasse.Percentual, 40m, regra, repasse);

    private static LinhaDeRepasse Guia(decimal pago, decimal repasse) =>
        new(Guid.NewGuid(), 1001, 1, "10101012", "Consulta fictícia", 1, Guid.NewGuid(), Dia, BaseDoRepasse.Recebido, pago, Guid.NewGuid(), TipoDeRepasse.Percentual, 60m, repasse);

    private static EntradaDaConferencia Entrada(params LinhaDaProducao[] linhas) =>
        new(linhas.Sum(l => l.Valor), linhas, [], 0);

    [Fact]
    public void Tudo_certo_nao_tem_item_e_deixa_fechar()
    {
        var itens = RegrasDaConferencia.Conferir(Entrada(Linha(200m, 80m), Linha(150m, 60m, paciente: "Paciente Fictício B")) with { Guias = [Guia(100m, 60m)], Total = 200m });

        itens.Should().BeEmpty();
        RegrasDaConferencia.Titulo(NivelDaConferencia.Ok).Should().Be("Tudo certo para fechar");
    }

    [Fact]
    public void Repasse_maior_que_tudo_o_que_entrou_bloqueia()
    {
        var itens = RegrasDaConferencia.Conferir(Entrada(Linha(100m, 150m, regra: "R$ 150,00 por consulta")));

        var bloqueio = itens.Should().ContainSingle(i => i.Nivel == NivelDaConferencia.Bloqueio).Which;
        bloqueio.Assunto.Should().Be(AssuntoDaConferencia.AcimaDaBase);
        bloqueio.Frase.Should().Contain("é maior do que tudo o que entrou");
        itens[0].Should().Be(bloqueio, "o bloqueio vem primeiro");
        itens.Should().Contain(i => i.Nivel == NivelDaConferencia.Aviso && i.Frase.Contains("Regra usada: R$ 150,00 por consulta", StringComparison.Ordinal),
            "o aviso diz qual regra usou");
        RegrasDaConferencia.Bloqueio(Entrada(Linha(100m, 150m))).Should().NotBeNull();
    }

    [Fact]
    public void Uma_linha_acima_do_valor_pago_so_avisa_quando_o_total_ainda_cabe()
    {
        var itens = RegrasDaConferencia.Conferir(Entrada(Linha(30m, 50m), Linha(300m, 100m, paciente: "Paciente Fictício B")));

        itens.Should().ContainSingle().Which.Should().Match<ItemDaConferencia>(i => i.Nivel == NivelDaConferencia.Aviso && i.Assunto == AssuntoDaConferencia.AcimaDaBase);
    }

    [Fact]
    public void Repasse_zero_e_valor_pago_zero_avisam()
    {
        var itens = RegrasDaConferencia.Conferir(Entrada(Linha(200m, 80m), Linha(100m, 0m, paciente: "Paciente Fictício B"), Linha(0m, 0m, paciente: "Paciente Fictício C")));

        itens.Should().HaveCount(2).And.OnlyContain(i => i.Nivel == NivelDaConferencia.Aviso && i.Assunto == AssuntoDaConferencia.Zerado);
        itens.Select(i => i.Frase).Should().Contain(f => f.Contains("com repasse zero", StringComparison.Ordinal))
            .And.Contain(f => f.Contains("sem valor pago (R$ 0,00)", StringComparison.Ordinal));
    }

    [Fact]
    public void Mesmo_paciente_e_procedimento_na_mesma_data_em_atendimentos_diferentes_avisa_duplicidade()
    {
        var itens = RegrasDaConferencia.Conferir(Entrada(Linha(200m, 80m), Linha(200m, 80m), Linha(200m, 80m, paciente: "Paciente Fictício B")));

        itens.Should().ContainSingle().Which.Should().Match<ItemDaConferencia>(i => i.Assunto == AssuntoDaConferencia.Duplicidade && i.Nivel == NivelDaConferencia.Aviso);
        itens[0].Frase.Should().Be("1 paciente aparece com o mesmo procedimento duas vezes na mesma data. Confira se não foi lançado em dobro.");
    }

    [Fact]
    public void Duas_linhas_do_mesmo_atendimento_nao_sao_duplicidade()
    {
        var atendimento = Guid.NewGuid();
        RegrasDaConferencia.Conferir(Entrada(Linha(200m, 80m, atendimento: atendimento), Linha(200m, 80m, atendimento: atendimento))).Should().BeEmpty();
    }

    [Fact]
    public void Atendimento_ja_em_outro_fechamento_bloqueia()
    {
        var itens = RegrasDaConferencia.Conferir(Entrada(Linha(200m, 80m)) with { JaEmOutroFechamento = 2 });

        itens.Should().ContainSingle().Which.Should().Match<ItemDaConferencia>(i => i.Nivel == NivelDaConferencia.Bloqueio && i.Assunto == AssuntoDaConferencia.Duplicidade);
        itens[0].Frase.Should().StartWith("2 atendimentos já estão em outro fechamento.");
    }

    [Fact]
    public void Percentual_muito_acima_da_media_avisa_e_so_com_fechamentos_bastantes()
    {
        var acima = Entrada(Linha(100m, 70m)) with { MediaDoPercentual = 40m, FechamentosNaMedia = 3 };
        RegrasDaConferencia.Conferir(acima).Should().ContainSingle().Which.Frase
            .Should().Be("O repasse ficou em 70% do que entrou. Nos últimos 3 fechamentos, a média foi 40%. Confira se a regra mudou.");

        RegrasDaConferencia.Conferir(acima with { FechamentosNaMedia = 1 }).Should().BeEmpty("com um fechamento só não há média");
        RegrasDaConferencia.Conferir(acima with { MediaDoPercentual = 60m }).Should().BeEmpty("10 pontos acima ainda é o esperado");
    }

    [Fact]
    public void Atendimento_sem_regra_avisa_que_fica_de_fora()
    {
        var itens = RegrasDaConferencia.Conferir(Entrada(Linha(200m, 80m)) with { SemRegra = 3 });

        itens.Should().ContainSingle().Which.Should().Be(new ItemDaConferencia(NivelDaConferencia.Aviso, AssuntoDaConferencia.SemRegra,
            "3 atendimentos sem regra de repasse ficam de fora deste fechamento. Defina o valor em Valores do repasse para eles entrarem no próximo."));
    }

    [Fact]
    public void Periodo_que_nao_terminou_ou_ja_fechado_ou_cadastro_desativado_bloqueia_com_a_frase_do_motor()
    {
        var naoTerminou = Entrada(Linha(200m, 80m)) with { Impedimento = ("Novembro de 2026 ainda não terminou.", AssuntoDaConferencia.Periodo) };
        RegrasDaConferencia.Conferir(naoTerminou).Should().ContainSingle().Which.Should()
            .Be(new ItemDaConferencia(NivelDaConferencia.Bloqueio, AssuntoDaConferencia.Periodo, "Novembro de 2026 ainda não terminou."));

        var desativado = Entrada(Linha(200m, 80m)) with { Impedimento = ("O cadastro de pagamento está desativado.", AssuntoDaConferencia.CadastroDePagamento) };
        RegrasDaConferencia.Conferir(desativado).Single().Assunto.Should().Be(AssuntoDaConferencia.CadastroDePagamento);

        var fechado = Entrada(Linha(200m, 80m)) with { JaFechado = "Este mês já foi fechado." };
        RegrasDaConferencia.Conferir(fechado).Single().Should().Match<ItemDaConferencia>(i => i.Nivel == NivelDaConferencia.Bloqueio && i.Frase == "Este mês já foi fechado.");
    }

    [Fact]
    public void Sem_valor_a_fechar_bloqueia_e_competencia_fechada_no_financeiro_so_avisa()
    {
        RegrasDaConferencia.Conferir(new EntradaDaConferencia(0m, [], [], 0)).Single().Should()
            .Be(new ItemDaConferencia(NivelDaConferencia.Bloqueio, AssuntoDaConferencia.SemValor, "Não há valor de repasse a fechar."));

        var item = RegrasDaConferencia.Conferir(Entrada(Linha(200m, 80m)) with { ContaEntraEm = "dezembro de 2026" }).Single();
        item.Nivel.Should().Be(NivelDaConferencia.Aviso);
        item.Frase.Should().Be("O mês do repasse já foi fechado no financeiro: a conta a pagar entra em dezembro de 2026.");
    }

    [Fact]
    public void Vencimento_sugerido_dia_no_proprio_dia_e_mes_no_proximo_dia_10()
    {
        var hoje = new DateOnly(2026, 12, 17);
        RegrasDaConferencia.Vencimento(hoje, new DateOnly(2026, 12, 20)).Should().Be(new DateOnly(2026, 12, 20));
        RegrasDaConferencia.Vencimento(hoje, new DateOnly(2026, 12, 16)).Should().Be(hoje, "dia que passou vence hoje");
        RegrasDaConferencia.Vencimento(hoje, null).Should().Be(new DateOnly(2027, 1, 10));
        RegrasDaConferencia.Vencimento(new DateOnly(2026, 12, 5), null).Should().Be(new DateOnly(2026, 12, 10));
    }

    [Fact]
    public void O_titulo_e_o_pode_fechar_seguem_o_pior_nivel()
    {
        var aviso = new ItemDaConferencia(NivelDaConferencia.Aviso, AssuntoDaConferencia.SemRegra, "a");
        var bloqueio = new ItemDaConferencia(NivelDaConferencia.Bloqueio, AssuntoDaConferencia.Periodo, "b");
        ConferenciaDoRepasse Com(params ItemDaConferencia[] itens) => new(Guid.NewGuid(), "Dra. Fictícia", "outubro de 2026", 100m, 250m, 2, "40%", itens, Dia);

        Com().Should().Match<ConferenciaDoRepasse>(c => c.PodeFechar && c.Titulo == "Tudo certo para fechar");
        Com(aviso).Should().Match<ConferenciaDoRepasse>(c => c.PodeFechar && c.Titulo == "Atenção");
        Com(aviso, bloqueio).Should().Match<ConferenciaDoRepasse>(c => !c.PodeFechar && c.Titulo == "Não dá para fechar ainda");
    }
}
