using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>As regras do balcão sem banco: o preço que vale da tabela do particular, o pagamento (formas, troco, parcelas, desconto) e o fechamento cego.</summary>
public class RegrasDoBalcaoTests
{
    private static readonly Autor Joana = new(Guid.NewGuid(), "Joana Recepção");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Guid Livia = Guid.NewGuid();
    private static readonly Guid Caio = Guid.NewGuid();

    private static PrecoDoParticular Preco(TipoDeAgendamento tipo, decimal valor, string? codigo = null, Guid? prof = null, DateOnly? de = null) =>
        PrecoDoParticular.Criar(tipo, codigo, prof, "Consulta em consultório", valor, de ?? new DateOnly(2026, 1, 1), Joana, Agora);

    [Fact]
    public void O_preco_mais_especifico_vence_e_sem_preco_a_tabela_nao_inventa()
    {
        var geral = Preco(TipoDeAgendamento.Consulta, 280m);
        var daLivia = Preco(TipoDeAgendamento.Consulta, 350m, prof: Livia);
        var doCodigo = Preco(TipoDeAgendamento.Exame, 190m, codigo: "4090.1114");
        var doCodigoComCaio = Preco(TipoDeAgendamento.Exame, 220m, codigo: "40901114", prof: Caio);
        var tabela = new[] { geral, daLivia, doCodigo, doCodigoComCaio };
        var dia = new DateOnly(2026, 11, 12);

        TabelaDoParticular.PrecoPara(tabela, TipoDeAgendamento.Consulta, null, Livia, dia)!.Valor.Should().Be(350m, "o preço do profissional vence o geral");
        TabelaDoParticular.PrecoPara(tabela, TipoDeAgendamento.Consulta, null, Caio, dia)!.Valor.Should().Be(280m);
        TabelaDoParticular.PrecoPara(tabela, TipoDeAgendamento.Exame, "40901114", Caio, dia)!.Valor.Should().Be(220m, "código e profissional é o mais específico");
        TabelaDoParticular.PrecoPara(tabela, TipoDeAgendamento.Exame, "40901114", Livia, dia)!.Valor.Should().Be(190m);
        TabelaDoParticular.PrecoPara(tabela, TipoDeAgendamento.Exame, null, Caio, dia).Should().BeNull("exame sem código não pega o preço de um código");
        TabelaDoParticular.PrecoPara(tabela, TipoDeAgendamento.Retorno, null, Livia, dia).Should().BeNull("sem preço, nulo: a recepção não inventa");
        doCodigo.CodigoDoProcedimento.Should().Be("40901114", "o código guarda só os números");
    }

    // ── Preço por especialidade e por tipo de atendimento (dono, 24/11/2026) ──
    private static readonly Guid ConsultaDaAgenda = Guid.NewGuid();
    private static readonly Guid RetornoDaAgenda = Guid.NewGuid();

    private static PrecoDoParticular PrecoDe(decimal valor, string? especialidade = null, Guid? tipoDaAgenda = null, Guid? prof = null, DateOnly? de = null, string? codigo = null) =>
        PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, codigo, prof, "Consulta em consultório", valor, de ?? new DateOnly(2026, 1, 1), Joana, Agora, especialidade, tipoDaAgenda);

    [Fact]
    public void Tipo_de_atendimento_e_profissional_na_ordem_e_a_especialidade_nao_conta()
    {
        // v95 (dono, 29/11/2026: "retirar todo vínculo de especialidade"): profissional + tipo > profissional > tipo > geral; o código acima
        // de tudo. O preço antigo só por especialidade (sem tipo) não vale para nada; no preço com tipo, a especialidade é ignorada.
        var geral = PrecoDe(200m);
        var soDoTipo = PrecoDe(210m, tipoDaAgenda: ConsultaDaAgenda);
        var cardio = PrecoDe(240m, especialidade: "Cardiologia");
        var doRetorno = PrecoDe(0m, especialidade: "Cardiologia", tipoDaAgenda: RetornoDaAgenda);
        var daLivia = PrecoDe(320m, prof: Livia);
        var daLiviaConsulta = PrecoDe(330m, prof: Livia, tipoDaAgenda: ConsultaDaAgenda);
        var tabela = new[] { geral, soDoTipo, cardio, doRetorno, daLivia, daLiviaConsulta };
        var dia = new DateOnly(2026, 11, 24);
        decimal? Valor(Guid prof, string? esp, Guid? tipo) => TabelaDoParticular.PrecoPara(tabela, TipoDeAgendamento.Consulta, null, prof, dia, esp, tipo)?.Valor;

        Valor(Livia, null, ConsultaDaAgenda).Should().Be(330m, "profissional + tipo de atendimento é o mais específico");
        Valor(Livia, null, RetornoDaAgenda).Should().Be(320m, "a exceção do profissional vence o tipo");
        Valor(Caio, null, ConsultaDaAgenda).Should().Be(210m, "o preço do tipo");
        Valor(Caio, "Dermatologia", ConsultaDaAgenda).Should().Be(210m, "a especialidade passada não muda nada");
        Valor(Caio, null, RetornoDaAgenda).Should().Be(0m, "o retorno a R$ 0 é preço (a especialidade guardada nele é ignorada)");
        Valor(Caio, "Cardiologia", null).Should().Be(200m, "o preço antigo só por especialidade não vale: fica o geral");
        cardio.Legado.Should().BeTrue();
        cardio.ServePara(TipoDeAgendamento.Consulta, null, Caio, "Cardiologia").Should().BeFalse("prova negativa: nem com a especialidade certa");
        PrecoDe(500m, tipoDaAgenda: ConsultaDaAgenda, codigo: "10101012").Especificidade
            .Should().BeGreaterThan(daLiviaConsulta.Especificidade, "o código do procedimento continua acima de tudo");
    }

    [Fact]
    public void Vigencia_preco_novo_do_mesmo_tipo_fecha_o_anterior_e_outro_tipo_nao()
    {
        var antigo = PrecoDe(230m, especialidade: "Cardiologia", tipoDaAgenda: ConsultaDaAgenda);
        antigo.MesmaChave(TipoDeAgendamento.Consulta, null, null, null, ConsultaDaAgenda).Should().BeTrue("v95: a especialidade não faz parte da chave");
        antigo.MesmaChave(TipoDeAgendamento.Consulta, null, null, "Cardiologia", RetornoDaAgenda).Should().BeFalse("outro tipo de atendimento é outro preço");
        PrecoDe(240m, especialidade: "Cardiologia").MesmaChave(TipoDeAgendamento.Consulta, null, null).Should().BeFalse("o preço antigo só por especialidade não é a chave de nada");
        antigo.EncerrarAntesDe(new DateOnly(2026, 11, 24), Joana, Agora);
        var novo = PrecoDe(250m, tipoDaAgenda: ConsultaDaAgenda, de: new DateOnly(2026, 11, 24));
        decimal? Em(DateOnly d) => TabelaDoParticular.PrecoPara([antigo, novo], TipoDeAgendamento.Consulta, null, Caio, d, null, ConsultaDaAgenda)?.Valor;
        Em(new DateOnly(2026, 11, 23)).Should().Be(230m);
        Em(new DateOnly(2026, 11, 24)).Should().Be(250m);
        FluentActions.Invoking(() => PrecoDe(-1m)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("valor");
    }

    [Fact]
    public void Vigencia_preco_novo_fecha_o_anterior_e_nao_comeca_antes_dele()
    {
        var antigo = Preco(TipoDeAgendamento.Consulta, 250m, de: new DateOnly(2026, 1, 1));
        antigo.EncerrarAntesDe(new DateOnly(2026, 11, 1), Joana, Agora);
        var novo = Preco(TipoDeAgendamento.Consulta, 280m, de: new DateOnly(2026, 11, 1));

        antigo.VigenteAte.Should().Be(new DateOnly(2026, 10, 31));
        TabelaDoParticular.PrecoPara([antigo, novo], TipoDeAgendamento.Consulta, null, Livia, new DateOnly(2026, 10, 31))!.Valor.Should().Be(250m);
        TabelaDoParticular.PrecoPara([antigo, novo], TipoDeAgendamento.Consulta, null, Livia, new DateOnly(2026, 11, 1))!.Valor.Should().Be(280m);
        var antes = () => novo.EncerrarAntesDe(new DateOnly(2026, 10, 1), Joana, Agora);
        antes.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("vigenteDe");

        // Zero vale desde 24/11 (dono: "Cardiologia · Retorno R$ 0"); negativo, não.
        var semValor = () => Preco(TipoDeAgendamento.Consulta, -0.01m);
        semValor.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("valor");
        var codigoCurto = () => Preco(TipoDeAgendamento.Exame, 10m, codigo: "123");
        codigoCurto.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("codigo");
    }

    [Fact]
    public void Pagamento_dividido_soma_o_total_com_troco_no_dinheiro_e_desconto_na_primeira_forma()
    {
        var partes = RegrasDoBalcao.ConferirPagamento(315m, 31.50m,
        [
            new ParteInformada(FormaNoBalcao.Pix, 200m),
            new ParteInformada(FormaNoBalcao.Dinheiro, 83.50m, Entregue: 100m),
        ]);

        partes.Should().HaveCount(2);
        partes[0].Should().Be(new ParteConferida(FormaNoBalcao.Pix, 200m, 231.50m, 31.50m, null, null, null, null), "o desconto abate na primeira forma");
        partes[1].Troco.Should().Be(16.50m);
        partes.Sum(p => p.Principal).Should().Be(315m, "o principal abate o valor cobrado inteiro");
        partes.Sum(p => p.Principal - p.Desconto).Should().Be(283.50m, "e entra o total pago");
    }

    [Theory]
    [InlineData(100, 0, "formas", 90, null, null)]        // falta
    [InlineData(100, 0, "formas", 110, null, null)]       // passa
    [InlineData(100, 100, "desconto", 0.01, null, null)]  // desconto do tamanho do valor
    [InlineData(100, 0, "entregue", 100, 90.0, null)]       // entregue menor que a parte
    [InlineData(100, 0, "parcelas", 100, null, 13)]       // parcelas demais
    public void Pagamento_que_nao_fecha_e_recusado_com_o_campo(decimal valor, decimal desconto, string campo, decimal parte, double? entregue, int? parcelas)
    {
        var forma = parcelas is null ? FormaNoBalcao.Dinheiro : FormaNoBalcao.CartaoDeCredito;
        var conferir = () => RegrasDoBalcao.ConferirPagamento(valor, desconto, [new ParteInformada(forma, parte, (decimal?)entregue, parcelas)]);
        conferir.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be(campo);
    }

    /// <summary>v117 (dono, 07/12/2026: "paga tudo no ato"): a recusa diz quanto falta e o que fazer.</summary>
    [Fact]
    public void Quando_as_formas_nao_fecham_o_total_a_frase_diz_o_que_fazer()
    {
        var falta = () => RegrasDoBalcao.ConferirPagamento(250m, 0m, [new ParteInformada(FormaNoBalcao.Dinheiro, 100m)]);
        falta.Should().Throw<RegraVioladaException>().Which.Message.Should().StartWith("Falta ").And.Contain("150,00").And.Contain("Some mais uma forma").And.Contain("paga tudo agora");
        var passa = () => RegrasDoBalcao.ConferirPagamento(250m, 0m, [new ParteInformada(FormaNoBalcao.Dinheiro, 300m)]);
        passa.Should().Throw<RegraVioladaException>().Which.Message.Should().StartWith("Passou ").And.Contain("Diminua");
    }

    [Fact]
    public void Troco_parcelas_e_autorizacao_so_onde_fazem_sentido()
    {
        var trocoNoPix = () => RegrasDoBalcao.ConferirPagamento(50m, 0m, [new ParteInformada(FormaNoBalcao.Pix, 50m, Entregue: 60m)]);
        trocoNoPix.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("entregue");
        var parceladoNoDebito = () => RegrasDoBalcao.ConferirPagamento(50m, 0m, [new ParteInformada(FormaNoBalcao.CartaoDeDebito, 50m, Parcelas: 2)]);
        parceladoNoDebito.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("parcelas");
        var autorizacaoNoDinheiro = () => RegrasDoBalcao.ConferirPagamento(50m, 0m, [new ParteInformada(FormaNoBalcao.Dinheiro, 50m, Autorizacao: "123456")]);
        autorizacaoNoDinheiro.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("autorizacao");
        var formaRepetida = () => RegrasDoBalcao.ConferirPagamento(50m, 0m, [new ParteInformada(FormaNoBalcao.Pix, 25m), new ParteInformada(FormaNoBalcao.Pix, 25m)]);
        formaRepetida.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("formas");

        var credito = RegrasDoBalcao.ConferirPagamento(600m, 0m, [new ParteInformada(FormaNoBalcao.CartaoDeCredito, 600m, Parcelas: 3, Autorizacao: " A1B2C3 ")]).Single();
        (credito.Parcelas, credito.Autorizacao).Should().Be((3, "A1B2C3"));
        RegrasDoBalcao.ConferirPagamento(80m, 0m, [new ParteInformada(FormaNoBalcao.CartaoDeCredito, 80m)]).Single().Parcelas.Should().Be(1, "crédito sem parcelas é à vista");
        RegrasDoBalcao.Troco(50m, 43.20m).Should().Be(6.80m);
    }

    [Fact]
    public void Recebimento_pede_motivo_no_desconto_e_fora_da_tabela_e_estorno_e_pedido_so_por_quem_recebeu()
    {
        var partes = RegrasDoBalcao.ConferirPagamento(280m, 30m, [new ParteInformada(FormaNoBalcao.Dinheiro, 250m)]).Select(p => (p, Guid.NewGuid())).ToList();
        RecebimentoNoBalcao Registrar(decimal? tabela, decimal valor, decimal desconto, string? motivo, IReadOnlyList<(ParteConferida, Guid)> formas) =>
            RecebimentoNoBalcao.Registrar(1, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Consulta", tabela, valor, desconto, motivo, formas,
                Guid.NewGuid(), new DateOnly(2026, 11, 12), Joana, Agora);

        var semMotivo = () => Registrar(280m, 280m, 30m, " ", partes);
        semMotivo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
        var cheio = RegrasDoBalcao.ConferirPagamento(300m, 0m, [new ParteInformada(FormaNoBalcao.Dinheiro, 300m)]).Select(p => (p, Guid.NewGuid())).ToList();
        var foraSemMotivo = () => Registrar(280m, 300m, 0m, null, cheio);
        foraSemMotivo.Should().Throw<RegraVioladaException>().Which.Message.Should().Contain("diferente da tabela");

        var r = Registrar(280m, 280m, 30m, "Retorno em 30 dias", partes);
        (r.Total, r.ForaDaTabela, r.Motivo, r.NumeroFormatado).Should().Be((250m, false, "Retorno em 30 dias", "2026-000001"));
        r.Codigo.Should().MatchRegex("^[0-9A-F]{4}-[0-9A-F]{4}$");

        var outra = () => r.PedirEstorno("Cobrado em dobro", new Autor(Guid.NewGuid(), "Outra Pessoa"), Agora);
        outra.Should().Throw<RegraVioladaException>().Which.Message.Should().Contain("de quem recebeu");
        r.PedirEstorno("Cobrado em dobro", Joana, Agora);
        r.EstornoPedido.Should().BeTrue();
        var deNovo = () => r.PedirEstorno("De novo", Joana, Agora);
        deNovo.Should().Throw<RegraVioladaException>();
        r.RegistrarEstorno("Cobrado em dobro: devolvido em dinheiro", new Autor(Guid.NewGuid(), "Renata Gestora"), Agora);
        (r.Estornado, r.EstornoPedido).Should().Be((true, false));
    }

    [Fact]
    public void Fechamento_cego_guarda_contado_e_esperado_e_a_conferencia_pede_observacao_na_diferenca()
    {
        var caixa = CaixaDoBalcao.Abrir(Guid.NewGuid(), Joana, new DateOnly(2026, 11, 12), Agora);
        var negativo = () => caixa.FecharCego(new ContagemDoCaixa(-1, 0, 0, 0), ContagemDoCaixa.Zero, Joana, Agora);
        negativo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("dinheiro");
        var outra = () => caixa.FecharCego(ContagemDoCaixa.Zero, ContagemDoCaixa.Zero, new Autor(Guid.NewGuid(), "Outra"), Agora);
        outra.Should().Throw<RegraVioladaException>().Which.Message.Should().Contain("só o próprio caixa");
        var cedo = () => caixa.Conferir(null, Joana, Agora);
        cedo.Should().Throw<RegraVioladaException>();

        caixa.FecharCego(new ContagemDoCaixa(140m, 200m, 0m, 95m), new ContagemDoCaixa(150m, 200m, 0m, 95m), Joana, Agora);
        caixa.Diferenca.Should().Be(new ContagemDoCaixa(-10m, 0, 0, 0));
        var semObservacao = () => caixa.Conferir(" ", new Autor(Guid.NewGuid(), "Renata Gestora"), Agora);
        semObservacao.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("observacao");
        caixa.Conferir("Troco dado a mais; conversado com a recepção.", new Autor(Guid.NewGuid(), "Renata Gestora"), Agora);
        caixa.Conferido.Should().BeTrue();
    }

    /// <summary>v117 (LQ5): a segunda sessão ouve quem recebeu e a hora da clínica (UTC 13:42 = 10:42 em São Paulo).</summary>
    [Fact]
    public void Ja_recebido_diz_quem_e_a_hora_da_clinica()
    {
        JaRecebidoNoBalcao.Frase("Ana Recepção Fictícia", new DateTimeOffset(2026, 12, 7, 13, 42, 0, TimeSpan.Zero))
            .Should().Be("Já recebido por Ana Recepção Fictícia às 10:42.");
        JaRecebidoNoBalcao.Frase(" ", new DateTimeOffset(2026, 12, 7, 13, 42, 0, TimeSpan.Zero)).Should().StartWith("Já recebido às 10:42");
    }
}
