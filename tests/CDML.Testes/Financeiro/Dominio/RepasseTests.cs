using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Dominio;

/// <summary>O cálculo do repasse, sem banco: escolha da regra, vigência, arredondamento, faturado × recebido e o que fica de fora. Dados inventados.</summary>
public class RepasseTests
{
    private const string Consulta = "10101012";
    private const string Exame = "40304361";
    private static readonly Autor Renata = new(Guid.NewGuid(), "Renata Gestora");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Teste", "CRM", "123456", "SP", "225125");
    private static readonly Guid Profissional = Guid.NewGuid();
    private static readonly Guid ConvenioAlfa = Guid.NewGuid();
    private static readonly Guid ConvenioBeta = Guid.NewGuid();
    private static readonly DateOnly FimDeOutubro = new(2026, 10, 31);

    private static RegraDeRepasse Regra(decimal valor, TipoDeRepasse tipo = TipoDeRepasse.Percentual, BaseDoRepasse sobre = BaseDoRepasse.Faturado, Guid? convenio = null, string? procedimento = null,
        DateOnly? de = null, Guid? profissional = null) =>
        RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(profissional ?? Profissional, convenio, procedimento, procedimento is null ? null : "Procedimento fictício", tipo, valor, sobre, de ?? new DateOnly(2026, 1, 1)), Renata, Agora);

    /// <summary>Guia baixada em 20/10/2026 (atendimento no dia 5, salvo outro), com os preços dados.</summary>
    private static Guia Baixada(long numero, Guid convenio, DateOnly? atendimento = null, params (string Codigo, int Qtd, decimal Preco)[] itens)
    {
        var dia = atendimento ?? new DateOnly(2026, 10, 5);
        var g = Guia.Criar(numero, new DadosDaGuia(TipoDeGuia.SpSadt, convenio, Guid.NewGuid(), "Paciente Fictício", "0001234500", new DateOnly(2027, 1, 31), dia, Medica, null, null,
            itens.Select(i => (i.Codigo, (string?)null, i.Qtd)).ToList(), null, null, TipoDeAtendimento.Exame), Renata, Agora);
        g.AplicarPrecos(codigo => (itens.First(i => i.Codigo == codigo).Preco, "Procedimento fictício", "22"));
        g.MarcarPronta([]);
        g.Baixar("P-" + numero, new DateOnly(2026, 10, 20), Renata);
        return g;
    }

    [Fact]
    public void Escolhe_a_regra_mais_especifica_procedimento_e_convenio_depois_procedimento_depois_convenio_depois_geral()
    {
        var geral = Regra(30m);
        var doConvenio = Regra(40m, convenio: ConvenioAlfa);
        var doProcedimento = Regra(50m, procedimento: Exame);
        var dosDois = Regra(60m, convenio: ConvenioAlfa, procedimento: Exame);
        RegraDeRepasse[] regras = [geral, doConvenio, doProcedimento, dosDois];
        var dia = new DateOnly(2026, 10, 5);

        MotorDeRepasse.EscolherRegra(regras, Profissional, ConvenioAlfa, Exame, dia).Should().BeSameAs(dosDois);
        MotorDeRepasse.EscolherRegra(regras, Profissional, ConvenioBeta, Exame, dia).Should().BeSameAs(doProcedimento);
        MotorDeRepasse.EscolherRegra(regras, Profissional, ConvenioAlfa, Consulta, dia).Should().BeSameAs(doConvenio);
        MotorDeRepasse.EscolherRegra(regras, Profissional, ConvenioBeta, Consulta, dia).Should().BeSameAs(geral);
        MotorDeRepasse.EscolherRegra(regras, Guid.NewGuid(), ConvenioAlfa, Exame, dia).Should().BeNull("regra é de um profissional só");
        MotorDeRepasse.EscolherRegra([dosDois], Profissional, ConvenioAlfa, "4030.4361", dia).Should().BeSameAs(dosDois, "o código vale com ou sem pontuação");
    }

    [Fact]
    public void Vale_a_regra_vigente_na_data_do_atendimento_e_regra_encerrada_nao_se_apaga()
    {
        var antiga = Regra(40m);
        antiga.Encerrar(new DateOnly(2026, 9, 30), Renata, Agora);
        var nova = Regra(60m, de: new DateOnly(2026, 10, 1));
        RegraDeRepasse[] regras = [antiga, nova];

        MotorDeRepasse.EscolherRegra(regras, Profissional, ConvenioAlfa, Consulta, new DateOnly(2026, 9, 30)).Should().BeSameAs(antiga);
        MotorDeRepasse.EscolherRegra(regras, Profissional, ConvenioAlfa, Consulta, new DateOnly(2026, 10, 1)).Should().BeSameAs(nova);
        MotorDeRepasse.EscolherRegra(regras, Profissional, ConvenioAlfa, Consulta, new DateOnly(2025, 12, 31)).Should().BeNull("antes do início de qualquer regra");
        antiga.VigenteAte.Should().Be(new DateOnly(2026, 9, 30));
        antiga.EncerradaPorNome.Should().Be("Renata Gestora");
        antiga.ValeApartirDe(new DateOnly(2026, 10, 1)).Should().BeFalse();
        nova.ValeApartirDe(new DateOnly(2030, 1, 1)).Should().BeTrue();

        var deNovo = () => antiga.Encerrar(new DateOnly(2026, 10, 15), Renata, Agora);
        deNovo.Should().Throw<RegraVioladaException>().WithMessage("*já foi encerrada*");
        var antesDoInicio = () => nova.Encerrar(new DateOnly(2026, 9, 1), Renata, Agora);
        antesDoInicio.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("vigenteAte");
        nova.Encerrar(new DateOnly(2026, 9, 30), Renata, Agora);
        nova.VigenteEm(new DateOnly(2026, 10, 1)).Should().BeFalse("encerrada na véspera do início, nunca valeu");
    }

    [Theory]
    [InlineData(0, TipoDeRepasse.Percentual, "valor")]
    [InlineData(100.01, TipoDeRepasse.Percentual, "valor")]
    [InlineData(33.333, TipoDeRepasse.Percentual, "valor")]
    [InlineData(-5, TipoDeRepasse.ValorFixo, "valor")]
    [InlineData(10.005, TipoDeRepasse.ValorFixo, "valor")]
    public void Regra_recusa_valor_fora_do_que_o_dinheiro_aceita(decimal valor, TipoDeRepasse tipo, string campo)
    {
        var criar = () => Regra(valor, tipo);
        criar.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be(campo);
    }

    [Fact]
    public void Regra_em_frase_e_alcance()
    {
        Regra(60m, sobre: BaseDoRepasse.Recebido).EmFrase().Should().Be("60% do recebido nos convênios e do líquido no particular", "a regra para os dois diz os dois");
        Regra(37.5m).EmFrase().Should().Be("37,5% do faturado nos convênios e do líquido no particular");
        Regra(50m, TipoDeRepasse.ValorFixo).EmFrase().Should().Be("R$ 50,00 por procedimento faturado nos convênios e por item no particular (consulta e cada procedimento)");
        var especifica = Regra(40m, convenio: ConvenioAlfa, procedimento: "4030.4361");
        especifica.CodigoDoProcedimento.Should().Be(Exame);
        especifica.Especificidade.Should().Be(19, "procedimento (16) + convênio (2) + origem convênio (1): continua acima da regra só de convênio");
        especifica.TemOMesmoAlcance(Profissional, ConvenioAlfa, Exame).Should().BeTrue();
        especifica.TemOMesmoAlcance(Profissional, null, Exame).Should().BeFalse();
        Regra(40m).TemOMesmoAlcance(Profissional, null, "").Should().BeTrue();
    }

    [Theory]
    [InlineData(150.00, 60, 90.00)]
    [InlineData(33.35, 50, 16.68)] // 16,675: meio centavo vai para longe do zero
    [InlineData(0.01, 50, 0.01)]   // 0,005 → 0,01
    [InlineData(99.99, 33.33, 33.33)] // 33,326667 → 33,33
    [InlineData(10.00, 0.04, 0.00)]   // 0,004 → 0,00
    public void Percentual_usa_o_arredondamento_comercial_com_duas_casas(decimal valorBase, decimal percentual, decimal esperado)
    {
        Regra(percentual).Calcular(valorBase, 1).Should().Be(esperado);
    }

    [Fact]
    public void Valor_fixo_multiplica_pela_quantidade_e_sobre_o_recebido_so_e_devido_se_recebeu()
    {
        Regra(25m, TipoDeRepasse.ValorFixo).Calcular(80m, 3).Should().Be(75m);
        Regra(25m, TipoDeRepasse.ValorFixo, BaseDoRepasse.Recebido).Calcular(80m, 2).Should().Be(50m);
        Regra(25m, TipoDeRepasse.ValorFixo, BaseDoRepasse.Recebido).Calcular(0m, 2).Should().Be(0m);
    }

    [Fact]
    public void Sobre_o_faturado_a_guia_baixada_entra_com_o_valor_de_cada_procedimento()
    {
        var guia = Baixada(1, ConvenioAlfa, null, (Consulta, 1, 150m), (Exame, 2, 80m));
        var geral = Regra(60m);
        var doExame = Regra(40m, procedimento: Exame);

        var calculo = MotorDeRepasse.Calcular(Profissional, [guia], [geral, doExame], FimDeOutubro);

        calculo.DeFora.Should().BeEmpty();
        calculo.Linhas.Select(l => (l.CodigoDoProcedimento, l.Base, l.ValorBase, l.RegraId, l.Valor)).Should().Equal(
            (Consulta, BaseDoRepasse.Faturado, 150m, geral.Id, 90m),
            (Exame, BaseDoRepasse.Faturado, 160m, doExame.Id, 64m));
        calculo.Total.Should().Be(154m);
        calculo.Linhas.Should().OnlyContain(l => l.GuiaId == guia.Id && l.NumeroDaGuia == 1 && l.ConvenioId == ConvenioAlfa);
    }

    [Fact]
    public void Sobre_o_recebido_a_guia_so_entra_depois_de_paga_e_ate_la_fica_de_fora_com_o_motivo()
    {
        var regra = Regra(60m, sobre: BaseDoRepasse.Recebido);
        var guia = Baixada(1, ConvenioAlfa, null, (Consulta, 1, 150m));

        var antes = MotorDeRepasse.Calcular(Profissional, [guia], [regra], FimDeOutubro);
        antes.Linhas.Should().BeEmpty();
        antes.Total.Should().Be(0m);
        antes.DeFora.Should().ContainSingle().Which.Should().BeEquivalentTo(new { GuiaId = guia.Id, Motivo = MotivoDeFicarDeFora.AguardandoPagamento, ValorDaGuia = 150m });

        guia.RegistrarRetorno(150m, null, new DateOnly(2026, 11, 3));
        MotorDeRepasse.Calcular(Profissional, [guia], [regra], FimDeOutubro).DeFora.Should().ContainSingle("paga em novembro: ainda não é de outubro")
            .Which.Motivo.Should().Be(MotivoDeFicarDeFora.AguardandoPagamento);

        var novembro = MotorDeRepasse.Calcular(Profissional, [guia], [regra], new DateOnly(2026, 11, 30));
        novembro.DeFora.Should().BeEmpty();
        novembro.Linhas.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Base = BaseDoRepasse.Recebido, ValorBase = 150m, Valor = 90m });
    }

    [Fact]
    public void Glosa_em_recurso_espera_o_recurso_e_perda_entra_pelo_que_foi_pago_repartido_entre_os_procedimentos()
    {
        var regra = Regra(50m, sobre: BaseDoRepasse.Recebido);
        var guia = Baixada(1, ConvenioAlfa, null, (Consulta, 1, 100m), (Exame, 1, 50m), (Exame + "1", 1, 50m));
        guia.RegistrarRetorno(100m, "Quantidade acima do autorizado", new DateOnly(2026, 10, 28));

        MotorDeRepasse.Calcular(Profissional, [guia], [regra], FimDeOutubro).DeFora.Should().ContainSingle()
            .Which.Motivo.Should().Be(MotivoDeFicarDeFora.EmRecursoDeGlosa);

        guia.DarComoPerda("Recurso negado", Renata);
        var calculo = MotorDeRepasse.Calcular(Profissional, [guia], [regra], FimDeOutubro);
        calculo.Linhas.Select(l => l.ValorBase).Should().Equal(50m, 25m, 25m);
        calculo.Linhas.Sum(l => l.ValorBase).Should().Be(100m, "a soma das bases é o que o convênio pagou");
        calculo.Total.Should().Be(50m);

        var faturado = MotorDeRepasse.Calcular(Profissional, [guia], [Regra(50m)], FimDeOutubro);
        faturado.Total.Should().Be(100m, "sobre o faturado, a glosa não muda a base");
    }

    [Fact]
    public void Repartir_o_recebido_poe_a_sobra_de_centavos_no_primeiro_e_a_soma_bate()
    {
        MotorDeRepasse.RepartirRecebido(100m, [50m, 50m, 50m]).Should().Equal(33.34m, 33.33m, 33.33m);
        MotorDeRepasse.RepartirRecebido(150m, [100m, 50m]).Should().Equal(100m, 50m);
        MotorDeRepasse.RepartirRecebido(0m, [100m, 50m]).Should().Equal(0m, 0m);
        MotorDeRepasse.RepartirRecebido(10m, []).Should().BeEmpty();
    }

    [Fact]
    public void Sem_regra_a_guia_fica_de_fora_inteira_e_nao_entra_no_total()
    {
        var soDoExame = Regra(40m, procedimento: Exame);
        var comRegra = Baixada(1, ConvenioAlfa, null, (Exame, 1, 80m));
        var semRegra = Baixada(2, ConvenioAlfa, null, (Consulta, 1, 150m));
        var mista = Baixada(3, ConvenioAlfa, null, (Exame, 1, 80m), (Consulta, 1, 150m));

        var calculo = MotorDeRepasse.Calcular(Profissional, [comRegra, semRegra, mista], [soDoExame], FimDeOutubro);

        calculo.Linhas.Should().ContainSingle().Which.GuiaId.Should().Be(comRegra.Id);
        calculo.Total.Should().Be(32m);
        calculo.DeFora.Select(g => (g.NumeroDaGuia, g.Motivo, g.ValorDaGuia)).Should().Equal(
            (2L, MotivoDeFicarDeFora.SemRegra, 150m),
            (3L, MotivoDeFicarDeFora.SemRegra, 230m));
        calculo.DeFora.Should().OnlyContain(g => g.ProcedimentoSemRegra == "Procedimento fictício");
    }

    [Fact]
    public void Guia_nao_baixada_ou_baixada_depois_da_competencia_nem_aparece()
    {
        var rascunho = Guia.Criar(9, new DadosDaGuia(TipoDeGuia.Consulta, ConvenioAlfa, Guid.NewGuid(), "Paciente Fictício", null, null, new DateOnly(2026, 10, 5), Medica, null, null,
            [(Consulta, null, 1)], null, TipoDeConsulta.Primeira), Renata, Agora);
        var baixadaEmOutubro = Baixada(1, ConvenioAlfa, null, (Consulta, 1, 150m));

        var setembro = MotorDeRepasse.Calcular(Profissional, [rascunho, baixadaEmOutubro], [Regra(60m)], new DateOnly(2026, 9, 30));
        setembro.Linhas.Should().BeEmpty();
        setembro.DeFora.Should().BeEmpty();
        MotorDeRepasse.Calcular(Profissional, [rascunho, baixadaEmOutubro], [Regra(60m)], FimDeOutubro).Linhas.Should().ContainSingle();
    }

    [Fact]
    public void Fechamento_guarda_as_linhas_e_o_total_so_de_mes_terminado_e_com_valor()
    {
        var guia = Baixada(1, ConvenioAlfa, null, (Consulta, 1, 150m), (Exame, 2, 80m));
        var calculo = MotorDeRepasse.Calcular(Profissional, [guia], [Regra(60m)], FimDeOutubro);
        var quemRecebe = Guid.NewGuid();
        var hoje = new DateOnly(2026, 11, 12);

        var f = FechamentoDeRepasse.Fechar(Profissional, 2026, 10, calculo, quemRecebe, hoje, Renata, Agora);

        f.Total.Should().Be(186m);
        f.Itens.Should().HaveCount(2).And.OnlyContain(i => i.FechamentoId == f.Id && i.GuiaId == guia.Id);
        f.Itens.Select(i => i.ComoLinha()).Should().BeEquivalentTo(calculo.Linhas);
        (f.Ano, f.Mes, f.ProfissionalId, f.ContraparteId, f.FechadoPorNome).Should().Be((2026, 10, Profissional, quemRecebe, "Renata Gestora"));
        var titulo = Guid.NewGuid();
        f.LigarAoTitulo(titulo);
        f.TituloId.Should().Be(titulo);
        var outraConta = () => f.LigarAoTitulo(Guid.NewGuid());
        outraConta.Should().Throw<RegraVioladaException>();

        var mesCorrente = () => FechamentoDeRepasse.Fechar(Profissional, 2026, 11, calculo, quemRecebe, hoje, Renata, Agora);
        mesCorrente.Should().Throw<RegraVioladaException>().WithMessage("Novembro de 2026 ainda não terminou: o repasse fecha a partir de 01/12/2026.");
        FechamentoDeRepasse.ImpedimentoDeData(2026, 10, new DateOnly(2026, 10, 31)).Should().NotBeNull("o último dia do mês ainda é o mês");
        FechamentoDeRepasse.ImpedimentoDeData(2026, 10, new DateOnly(2026, 11, 1)).Should().BeNull();
        var vazio = () => FechamentoDeRepasse.Fechar(Profissional, 2026, 10, new CalculoDeRepasse([], []), quemRecebe, hoje, Renata, Agora);
        vazio.Should().Throw<RegraVioladaException>().WithMessage("Não há valor de repasse a fechar*");
        var mesInvalido = () => FechamentoDeRepasse.FimDaCompetencia(2026, 13);
        mesInvalido.Should().Throw<RegraVioladaException>();
    }

    [Fact]
    public void Estorno_guarda_quem_quando_e_por_que_marca_as_linhas_e_nao_se_repete()
    {
        var guia = Baixada(1, ConvenioAlfa, null, (Consulta, 1, 150m), (Exame, 2, 80m));
        var f = FechamentoDeRepasse.Fechar(Profissional, 2026, 10, MotorDeRepasse.Calcular(Profissional, [guia], [Regra(60m)], FimDeOutubro), Guid.NewGuid(), new DateOnly(2026, 11, 12), Renata, Agora);
        f.Vigente.Should().BeTrue();
        f.Itens.Should().OnlyContain(i => i.EstornadoEm == null);

        var semMotivo = () => f.Estornar("  ", Renata, Agora);
        semMotivo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
        var longo = () => f.Estornar(new string('x', 501), Renata, Agora);
        longo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
        f.Vigente.Should().BeTrue("recusa não estorna");

        var quando = Agora.AddDays(1);
        f.Estornar("  Percentual cadastrado errado ", Renata, quando);

        f.Vigente.Should().BeFalse();
        (f.EstornadoEm, f.EstornadoPorId, f.EstornadoPorNome, f.MotivoDoEstorno).Should().Be((quando, Renata.Id, "Renata Gestora", "Percentual cadastrado errado"));
        f.Itens.Should().HaveCount(2, "nada se apaga").And.OnlyContain(i => i.EstornadoEm == quando);
        f.Total.Should().Be(186m, "o valor do fechamento estornado continua registrado");
        var deNovo = () => f.Estornar("outra vez", Renata, Agora);
        deNovo.Should().Throw<RegraVioladaException>().WithMessage("Este mês já foi reaberto por Renata Gestora em 13/11/2026.");
    }
}
