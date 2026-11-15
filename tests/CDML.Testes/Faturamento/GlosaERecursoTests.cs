using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Faturamento;

/// <summary>
/// A glosa no recebível e o recurso em passos, sem banco (docs/decisoes/glosa-e-recurso.md). Hoje: 12/11/2026. Dados inventados.
/// </summary>
public class GlosaERecursoTests
{
    private static readonly Autor Diego = new(Guid.NewGuid(), "Diego Faturamento");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Novembro = new(2026, 11, 1);
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Teste", "CRM", "123456", "SP", "225125");

    /// <summary>Guia de R$ 150,00 baixada em 20/10 e com retorno em 01/11: pago o informado, o resto glosado (em recurso).</summary>
    private static Guia Glosada(decimal pago, long numero = 7)
    {
        var g = Guia.Criar(numero, new DadosDaGuia(TipoDeGuia.Consulta, Guid.NewGuid(), Guid.NewGuid(), "Paciente Fictício", "0001234500", new DateOnly(2027, 1, 31),
            new DateOnly(2026, 10, 5), Medica, null, null, [("10101012", null, 1)], null, TipoDeConsulta.Primeira), Diego, Agora);
        g.AplicarPrecos(_ => (150m, "Consulta fictícia", "22"));
        g.MarcarPronta([]);
        g.Baixar("P-" + numero, new DateOnly(2026, 10, 20), Diego);
        g.RegistrarRetorno(pago, pago < 150m ? "Cobrança em duplicidade" : null, new DateOnly(2026, 11, 1));
        return g;
    }

    private static Titulo Recebivel(decimal valor) =>
        Titulo.Criar(NaturezaDoTitulo.Receber, Guid.NewGuid(), "Convênio Fictício · competência 11/2026", null, Guid.NewGuid(), Novembro,
            [new ParcelaPlanejada(valor, new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 14))], null, null, OrigemDoTitulo.LoteDeConvenio, Diego, Agora, "faturamento:x:2026-11");

    private static void Receber(Titulo t, decimal valor) =>
        t.Baixar(new DadosDaBaixa(t.Parcelas[0].Id, Guid.NewGuid(), Hoje, valor, 0, 0, 0, null, null, null, null, null), null, Diego, Agora);

    [Fact]
    public void Glosa_abate_o_titulo_com_o_ajuste_gravado_com_autor_motivo_e_mes()
    {
        var guia = Glosada(100m);
        var titulo = Recebivel(300m);

        var ajuste = GlosaNoTitulo.Abater(guia, titulo, Novembro, Diego, Agora);

        titulo.ValorTotal.Should().Be(250m, "a glosa sai do a receber na hora");
        guia.ValorAbatidoDoTitulo.Should().Be(50m);
        ajuste.Should().NotBeNull();
        ajuste!.Should().Match<AjusteDeValorDoTitulo>(a => a.Valor == -50m && a.TituloId == titulo.Id && a.ParcelaId == titulo.Parcelas[0].Id && a.ReferenciaId == guia.Id
            && a.Origem == "glosa" && a.Competencia == Novembro && a.Data == new DateOnly(2026, 11, 1) && a.FeitoPorNome == "Diego Faturamento" && a.FeitoPorId == Diego.Id
            && a.Motivo == "Glosa da guia 7: Cobrança em duplicidade" && a.FeitoEm == Agora);
    }

    [Fact]
    public void Titulo_ja_recebido_em_parte_so_abate_o_saldo_em_aberto_e_nunca_fica_abaixo_do_recebido()
    {
        var guia = Glosada(100m);
        var titulo = Recebivel(150m);
        Receber(titulo, 120m);

        GlosaNoTitulo.AAbater(guia, titulo).Should().Be(30m, "o saldo em aberto é 30; os outros 20 da glosa já foram recebidos");
        GlosaNoTitulo.Abater(guia, titulo, Novembro, Diego, Agora)!.Valor.Should().Be(-30m);
        titulo.ValorTotal.Should().Be(120m);
        titulo.Parcelas[0].Saldo.Should().Be(0m);
        guia.ValorAbatidoDoTitulo.Should().Be(30m);

        var direto = () => Recebivel(150m).AbaterDoValor(150.01m, Hoje, Novembro, "glosa", null, "teste", Diego, Agora);
        direto.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("valor");
        var semMotivo = () => Recebivel(150m).AbaterDoValor(10m, Hoje, Novembro, "glosa", null, " ", Diego, Agora);
        semMotivo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
        var tresCasas = () => Recebivel(150m).AbaterDoValor(10.005m, Hoje, Novembro, "glosa", null, "x", Diego, Agora);
        tresCasas.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("valor");
    }

    [Fact]
    public void Glosa_total_zera_o_titulo_e_titulo_cancelado_nao_e_abatido_nem_recebe_devolucao()
    {
        var total = Glosada(0m);
        var titulo = Recebivel(150m);
        GlosaNoTitulo.Abater(total, titulo, Novembro, Diego, Agora)!.Valor.Should().Be(-150m);
        titulo.ValorTotal.Should().Be(0m, "a glosa total de tudo o que o título somava leva o valor a zero, sem recusa");

        var guia = Glosada(100m);
        var cancelado = Recebivel(150m);
        cancelado.Cancelar("lançado em duplicidade", Diego, Agora);
        GlosaNoTitulo.Abater(guia, cancelado, Novembro, Diego, Agora).Should().BeNull("título cancelado já não tem o que receber");
        cancelado.ValorTotal.Should().Be(150m);
        guia.ValorAbatidoDoTitulo.Should().Be(0m);
        GlosaNoTitulo.ADevolver(guia, cancelado, 50m).Should().Be(0m);
        var devolver = () => cancelado.DevolverAoValor(10m, Hoje, Novembro, "recurso", null, "x", Diego, Agora);
        devolver.Should().Throw<RegraVioladaException>().WithMessage("*cancelado*");
    }

    [Fact]
    public void Recurso_em_tres_passos_com_quem_fez_cada_um_e_as_recusas_de_cada_passo()
    {
        var guia = Glosada(100m);
        var semJustificativa = () => RecursoDeGlosa.Preparar(guia, "  ", Diego, Agora);
        semJustificativa.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("justificativa");
        var longa = () => RecursoDeGlosa.Preparar(guia, new string('a', 501), Diego, Agora);
        longa.Should().Throw<RegraVioladaException>().WithMessage("*500*");

        var r = RecursoDeGlosa.Preparar(guia, new string('a', 500), Diego, Agora);
        (r.Etapa, r.ValorRecorrido, r.PreparadoPorNome, r.GuiaId).Should().Be((EtapaDoRecurso.EmPreparo, 50m, "Diego Faturamento", guia.Id));
        r.ReescreverJustificativa("Cobrança única: o atendimento foi um só", Diego, Agora);
        r.Justificativa.Should().Be("Cobrança única: o atendimento foi um só");

        var antesDoEnvio = () => r.RegistrarResposta(guia, Hoje, ResultadoDoRecurso.Negado, null, Hoje, Diego, Agora);
        antesDoEnvio.Should().Throw<RegraVioladaException>().WithMessage("Registre o envio*");
        var futura = () => r.RegistrarEnvio(Hoje.AddDays(1), "PROT-1", guia.RetornoEm, Hoje, Diego, Agora);
        futura.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("data");
        var antesDoRetorno = () => r.RegistrarEnvio(new DateOnly(2026, 10, 31), "PROT-1", guia.RetornoEm, Hoje, Diego, Agora);
        antesDoRetorno.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("data");
        var semProtocolo = () => r.RegistrarEnvio(Hoje, " ", guia.RetornoEm, Hoje, Diego, Agora);
        semProtocolo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("protocolo");

        r.RegistrarEnvio(new DateOnly(2026, 11, 5), " PROT-1 ", guia.RetornoEm, Hoje, Diego, Agora);
        (r.Etapa, r.Protocolo, r.EnviadoEm, r.EnvioRegistradoPorNome).Should().Be((EtapaDoRecurso.Enviado, "PROT-1", new DateOnly(2026, 11, 5), "Diego Faturamento"));
        var reescrever = () => r.ReescreverJustificativa("outra", Diego, Agora);
        reescrever.Should().Throw<RegraVioladaException>().WithMessage("*já foi enviado*");
        var perda = () => RecursoDeGlosa.ConferirPerda(r);
        perda.Should().Throw<RegraVioladaException>().WithMessage("*registre a resposta antes de dar a glosa como perda*");

        var acatadoMenor = () => r.RegistrarResposta(guia, Hoje, ResultadoDoRecurso.Acatado, 40m, Hoje, Diego, Agora);
        acatadoMenor.Should().Throw<RegraVioladaException>().WithMessage("*acatado em parte*");
        var parteInteira = () => r.RegistrarResposta(guia, Hoje, ResultadoDoRecurso.AcatadoEmParte, 50m, Hoje, Diego, Agora);
        parteInteira.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("valorRecuperado");
        var parteSemValor = () => r.RegistrarResposta(guia, Hoje, ResultadoDoRecurso.AcatadoEmParte, null, Hoje, Diego, Agora);
        parteSemValor.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("valorRecuperado");
        var negadoComValor = () => r.RegistrarResposta(guia, Hoje, ResultadoDoRecurso.Negado, 1m, Hoje, Diego, Agora);
        negadoComValor.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("valorRecuperado");
        var antesDoEnviado = () => r.RegistrarResposta(guia, new DateOnly(2026, 11, 4), ResultadoDoRecurso.Negado, null, Hoje, Diego, Agora);
        antesDoEnviado.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("data");
        r.Etapa.Should().Be(EtapaDoRecurso.Enviado, "recusa não muda nada");
        guia.ValorPago.Should().Be(100m);

        r.RegistrarResposta(guia, Hoje, ResultadoDoRecurso.AcatadoEmParte, 20m, Hoje, Diego, Agora);
        (r.Etapa, r.Resultado, r.ValorRecuperado, r.RespostaRegistradaPorNome).Should().Be((EtapaDoRecurso.Respondido, ResultadoDoRecurso.AcatadoEmParte, 20m, "Diego Faturamento"));
        (guia.Situacao, guia.ValorPago, guia.ValorRecuperado, guia.GlosaEmAberto, guia.ValorGlosado).Should().Be((SituacaoDaGuia.EmRecurso, 120m, 20m, 30m, 50m),
            "em parte: o recuperado soma no pago; o resto segue em recurso até a gestora decidir; a glosa original fica como foi");
        var deNovo = () => r.RegistrarResposta(guia, Hoje, ResultadoDoRecurso.Negado, null, Hoje, Diego, Agora);
        deNovo.Should().Throw<RegraVioladaException>().WithMessage("*já foi registrada*");
        RecursoDeGlosa.ConferirPerda(r);
        guia.DarComoPerda("O convênio não paga o resto", Diego);
        (guia.Situacao, guia.GlosaEmAberto).Should().Be((SituacaoDaGuia.Perda, 30m), "a perda é só o que não voltou");
    }

    [Fact]
    public void Acatado_inteiro_deixa_a_guia_paga_e_devolve_ao_titulo_so_o_que_foi_abatido()
    {
        var guia = Glosada(100m);
        var titulo = Recebivel(150m);
        Receber(titulo, 120m);
        GlosaNoTitulo.Abater(guia, titulo, Novembro, Diego, Agora);
        var r = RecursoDeGlosa.Preparar(guia, "Cobrança única", Diego, Agora);
        r.RegistrarEnvio(Hoje, "PROT-2", guia.RetornoEm, Hoje, Diego, Agora);
        r.RegistrarResposta(guia, Hoje, ResultadoDoRecurso.Acatado, null, Hoje, Diego, Agora);

        (guia.Situacao, guia.ValorPago, r.ValorRecuperado).Should().Be((SituacaoDaGuia.Paga, 150m, 50m));
        GlosaNoTitulo.ADevolver(guia, titulo, 50m).Should().Be(30m, "só volta o que a glosa abateu (30); os outros 20 nunca saíram do título");
        var ajuste = GlosaNoTitulo.Devolver(guia, titulo, 50m, Hoje, Novembro, "PROT-2", Diego, Agora)!;
        (ajuste.Valor, ajuste.Origem, ajuste.Motivo).Should().Be((30m, "recurso", "Recurso acatado da guia 7 (protocolo PROT-2)"));
        titulo.ValorTotal.Should().Be(150m);
        guia.AbatidoSemDevolucao.Should().Be(0m);
        GlosaNoTitulo.Devolver(guia, titulo, 50m, Hoje, Novembro, "PROT-2", Diego, Agora).Should().BeNull("nada volta duas vezes");
    }

    [Fact]
    public void Perda_nao_abate_o_titulo_de_novo()
    {
        var guia = Glosada(100m);
        var titulo = Recebivel(150m);
        GlosaNoTitulo.Abater(guia, titulo, Novembro, Diego, Agora);
        guia.DarComoPerda("Sem documento para recorrer", Diego);
        titulo.ValorTotal.Should().Be(100m, "a perda só muda a guia: a glosa já saiu do a receber no retorno");
        guia.ValorAbatidoDoTitulo.Should().Be(50m);
    }

    [Fact]
    public void Repasse_sobre_o_recebido_espera_o_recurso_e_depois_usa_o_pago_mais_o_recuperado()
    {
        var profissional = Guid.NewGuid();
        var regra = RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(profissional, null, null, null, TipoDeRepasse.Percentual, 50m, BaseDoRepasse.Recebido, new DateOnly(2026, 1, 1)), Diego, Agora);
        var faturado = RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(profissional, null, null, null, TipoDeRepasse.Percentual, 50m, BaseDoRepasse.Faturado, new DateOnly(2026, 1, 1)), Diego, Agora);
        var guia = Glosada(100m);
        var r = RecursoDeGlosa.Preparar(guia, "Cobrança única", Diego, Agora);
        r.RegistrarEnvio(Hoje, "PROT-3", guia.RetornoEm, Hoje, Diego, Agora);
        r.RegistrarResposta(guia, Hoje, ResultadoDoRecurso.AcatadoEmParte, 20m, Hoje, Diego, Agora);

        var fim = new DateOnly(2026, 11, 30);
        var emRecurso = MotorDeRepasse.Calcular(profissional, [guia], [regra], fim);
        emRecurso.Linhas.Should().BeEmpty("em parte: o resto ainda está em recurso; a guia espera, como antes");
        emRecurso.DeFora.Should().ContainSingle().Which.Motivo.Should().Be(MotivoDeFicarDeFora.EmRecursoDeGlosa);

        guia.DarComoPerda("O resto não volta", Diego);
        var depois = MotorDeRepasse.Calcular(profissional, [guia], [regra], fim);
        depois.Linhas.Should().ContainSingle().Which.Should().Match<LinhaDeRepasse>(l => l.ValorBase == 120m && l.Valor == 60m,
            "a base é só o que entrou: os 100 pagos mais os 20 recuperados; os 30 perdidos não geram repasse");

        // Sobre o faturado, a base é a guia baixada (decisão de financeiro-repasses.md, regra 7): a glosa não muda a base.
        MotorDeRepasse.Calcular(profissional, [Glosada(100m, 8)], [faturado], fim).Linhas.Single().ValorBase.Should().Be(150m);
    }
}
