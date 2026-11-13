using System.Text;
using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

public class VencimentoDoRestoTests
{
    private static readonly CalendarioFalso Calendario = new();

    [Theory]
    [InlineData("2026-11-20", "2026-11-12", "2026-11-20")]
    [InlineData("2026-11-12", "2026-11-12", "2026-11-26")]
    [InlineData("2026-11-05", "2026-11-12", "2026-11-26")]
    [InlineData("2026-11-05", "2026-11-14", "2026-11-30")]
    public void Mantem_o_combinado_se_ainda_nao_venceu_senao_14_dias_no_dia_util(string vencimento, string recebimento, string esperado)
    {
        VencimentoDoResto.Sugerir(DateOnly.Parse(vencimento, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(recebimento, System.Globalization.CultureInfo.InvariantCulture), Calendario.ProximoDiaUtil)
            .Should().Be(DateOnly.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture));
    }
}

public class LeiturasDoPainelTests
{
    private static MemoryStream Arquivo(string texto) => new(Encoding.UTF8.GetBytes(texto));

    [FatoComBanco]
    public async Task Serie_do_mes_bate_com_o_painel_e_traz_hoje_e_o_abaixo_do_previsto()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var consulta = await a.CategoriaAsync("1.01");
        var ana = await a.ContraparteAsync("Ana Teste Ferreira");
        var carlos = await a.ContraparteAsync("Carlos Teste Silva");
        var fornecedor = await a.ContraparteAsync("Fornecedor Exemplo", TipoDeContraparte.Fornecedor);
        var (_, ana1) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, ana, "Consulta", null, consulta, new DateOnly(2026, 11, 1), [new ParcelaInformada(1000m, new DateOnly(2026, 11, 5))]));
        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, ana, "Retorno", null, consulta, new DateOnly(2026, 11, 1), [new ParcelaInformada(500m, new DateOnly(2026, 11, 20))]));
        var (_, carlos1) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, carlos, "Exame", null, consulta, new DateOnly(2026, 11, 1), [new ParcelaInformada(300m, new DateOnly(2026, 11, 12))]));
        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Material", null, await a.CategoriaAsync("7.01"), new DateOnly(2026, 11, 1), [new ParcelaInformada(80m, new DateOnly(2026, 11, 18))]));
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(ana1, banco, new DateOnly(2026, 11, 5), 400m))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(carlos1, banco, new DateOnly(2026, 11, 12), 200m))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeMovimentos>().LancarTarifaAsync(new TarifaInformada(banco, new DateOnly(2026, 11, 12), 12.90m))).Sucesso.Should().BeTrue();

        var serie = await a.Servico<ILeiturasDoPainel>().SerieDoMesAsync(2026, 11);
        var painel = await a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync();

        serie.Dias.Should().HaveCount(30);
        serie.Hoje.Should().Be(new DateOnly(2026, 11, 12));
        serie.Dias.Single(d => d.Dia == new DateOnly(2026, 11, 5)).Should().Be(new DiaDaSerie(new DateOnly(2026, 11, 5), 400m, 1000m, 400m, 1000m));
        serie.RecebidoAteHoje.Should().Be(600m);
        serie.PrevistoAteHoje.Should().Be(1300m);
        serie.AbaixoDoPrevistoAteHoje.Should().Be(700m);
        serie.TotalPrevisto.Should().Be(1800m);
        serie.TotalRecebido.Should().Be(painel.EntradasNoMes, "o total do gráfico é o mesmo do painel");
        serie.TotalPrevisto.Should().Be(painel.EntradasPrevistasNoMes);
        serie.Dias.Select(d => (d.Dia, d.Recebido, d.Previsto)).Should().Equal(painel.RecebidoDiaADia.Select(p => (p.Dia, p.Realizado, p.Previsto)));
        serie.Dias[^1].RecebidoAcumulado.Should().Be(serie.TotalRecebido);

        var dezembro = await a.Servico<ILeiturasDoPainel>().SerieDoMesAsync(2026, 12);
        dezembro.Hoje.Should().BeNull();
        dezembro.RecebidoAteHoje.Should().Be(0m);
        dezembro.AbaixoDoPrevistoAteHoje.Should().Be(0m);

        var leituras = a.Servico<ILeiturasDoPainel>();
        var hoje = await leituras.ResumoDoPeriodoAsync(PeriodoDoPainel.Hoje);
        (hoje.Inicio, hoje.Fim).Should().Be((new DateOnly(2026, 11, 12), new DateOnly(2026, 11, 12)));
        hoje.Serie.TotalRecebido.Should().Be(200m);
        hoje.Serie.TotalPrevisto.Should().Be(300m);
        hoje.AReceberEmAberto.Should().Be(new TotalComQuantidade(100m, 1, new DateOnly(2026, 11, 12)));
        hoje.Saidas.Should().Be(12.90m);
        var trinta = await a.Servico<ILeiturasDoPainel>().ResumoDoPeriodoAsync(PeriodoDoPainel.Proximos30Dias);
        (trinta.Inicio, trinta.Fim).Should().Be((new DateOnly(2026, 11, 12), new DateOnly(2026, 12, 11)));
        trinta.Serie.Dias.Should().HaveCount(30);
        trinta.AReceberEmAberto.Valor.Should().Be(600m, "o resto do Carlos (100) e o retorno da Ana (500); o vencido de 05/11 fica fora");
        trinta.APagarEmAberto.Valor.Should().Be(80m);
        var mes = await a.Servico<ILeiturasDoPainel>().ResumoDoPeriodoAsync(PeriodoDoPainel.MesAtual);
        mes.Serie.TotalRecebido.Should().Be(serie.TotalRecebido);
        mes.Saidas.Should().Be(painel.SaidasNoMes);
    }

    [FatoComBanco]
    public async Task Saldo_por_conta_soma_o_saldo_do_painel_e_traz_a_data_do_extrato_conciliado()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento", saldoInicial: 1000m);
        var caixa = await a.ContaAsync("Caixa da recepção", TipoDeContaFinanceira.CaixaFisico, 200m);
        var previa = await a.Servico<IServicoDeConciliacao>().LerExtratoAsync(banco, Arquivo("2026-11-03;-50.00;TARIFA;T1\n2026-11-08;120.00;PIX RECEBIDO;P1\n"), "x.ofx", FormatoDeExtrato.Ofx);
        await a.Servico<IServicoDeConciliacao>().ConfirmarImportacaoAsync(banco, previa.Valor!.ChaveDoArquivo, "x.ofx", FormatoDeExtrato.Ofx);

        var antes = (await a.Servico<ILeiturasDoPainel>().SaldosPorContaAsync()).Contas.Single(c => c.ContaId == banco);
        antes.ConciliadoAte.Should().Be(new DateOnly(2026, 11, 2), "a primeira linha sem par é de 03/11");
        antes.UltimoExtratoAte.Should().Be(new DateOnly(2026, 11, 8));

        var tarifa = (await a.Servico<IServicoDeConciliacao>().ObterAsync(banco))!.Linhas.Single(l => l.Valor == -50m);
        (await a.Servico<IServicoDeConciliacao>().LancarAPartirDaLinhaAsync(new LancamentoDaLinha(tarifa.LinhaId, ComoLancarALinha.Tarifa))).Sucesso.Should().BeTrue();

        var saldos = await a.Servico<ILeiturasDoPainel>().SaldosPorContaAsync();
        var painel = await a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync();
        saldos.Total.Should().Be(painel.SaldoNasContas);
        saldos.Contas.Select(c => c.Nome).Should().Equal("Banco Fictício · movimento", "Caixa da recepção");
        var b = saldos.Contas[0];
        b.Saldo.Should().Be(950m);
        b.ConciliadoAte.Should().Be(new DateOnly(2026, 11, 7), "03/11 resolvida; a próxima sem par é de 08/11");
        b.UltimoExtratoAte.Should().Be(new DateOnly(2026, 11, 8));
        var c = saldos.Contas.Single(x => x.ContaId == caixa);
        c.Saldo.Should().Be(200m);
        c.ConciliadoAte.Should().BeNull();
        c.UltimoExtratoAte.Should().BeNull();
    }

    [FatoComBanco]
    public async Task Ultima_forma_e_conta_do_devedor_vem_do_ultimo_recebimento_vivo_e_nunca_e_palpite()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var reserva = await a.ContaAsync("Banco Fictício · reserva");
        var consulta = await a.CategoriaAsync("1.01");
        var formas = await a.Servico<IServicoDeCadastrosFinanceiros>().ListarFormasDePagamentoAsync();
        var pix = formas.Single(f => f.Nome == "Pix").Id;
        var transferencia = formas.Single(f => f.Nome == "Transferência").Id;
        var ana = await a.ContraparteAsync("Ana Teste Ferreira");
        var semHistorico = await a.ContraparteAsync("Paciente Sem Histórico");

        (await a.Servico<ILeiturasDoPainel>().UltimoRecebimentoAsync(semHistorico)).Should().BeNull("sem histórico, nada vem preenchido");

        var (_, parcela) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, ana, "Pacote", null, consulta, new DateOnly(2026, 11, 1), [new ParcelaInformada(1000m, new DateOnly(2026, 11, 20))]));
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, new DateOnly(2026, 11, 5), 100m, FormaDePagamentoId: pix))).Sucesso.Should().BeTrue();
        var segundo = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, reserva, new DateOnly(2026, 11, 10), 100m, FormaDePagamentoId: transferencia));

        var ultimo = await a.Servico<ILeiturasDoPainel>().UltimoRecebimentoAsync(ana);
        ultimo.Should().Be(new UltimoRecebimentoDoDevedor(ana, new DateOnly(2026, 11, 10), transferencia, "Transferência", reserva, "Banco Fictício · reserva"));

        (await a.Servico<IServicoDeMovimentos>().EstornarAsync(segundo.Valor, "Transferência devolvida")).Sucesso.Should().BeTrue();
        var depoisDoEstorno = await a.Servico<ILeiturasDoPainel>().UltimoRecebimentoAsync(ana);
        depoisDoEstorno!.Em.Should().Be(new DateOnly(2026, 11, 5));
        depoisDoEstorno.FormaDePagamentoId.Should().Be(pix);
        depoisDoEstorno.ContaFinanceiraId.Should().Be(banco);

        (await a.Servico<IServicoDeCadastrosFinanceiros>().DefinirFormaDePagamentoAtivaAsync(pix, false)).Sucesso.Should().BeTrue();
        var formaDesativada = await a.Servico<ILeiturasDoPainel>().UltimoRecebimentoAsync(ana);
        formaDesativada!.FormaDePagamentoId.Should().BeNull("forma desativada não volta preenchida");
        formaDesativada.FormaDePagamento.Should().BeNull();
        formaDesativada.ContaFinanceiraId.Should().Be(banco);
    }

    [FatoComBanco]
    public async Task Vencimento_do_resto_sugerido_pela_regra_e_nulo_para_parcela_quitada()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var consulta = await a.CategoriaAsync("1.01");
        var ana = await a.ContraparteAsync("Ana Teste Ferreira");
        var (_, futura) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, ana, "Retorno", null, consulta, new DateOnly(2026, 11, 1), [new ParcelaInformada(500m, new DateOnly(2026, 11, 20))]));
        var (_, deHoje) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, ana, "Consulta", null, consulta, new DateOnly(2026, 11, 1), [new ParcelaInformada(1100m, new DateOnly(2026, 11, 12))]));

        var mantem = await a.Servico<ILeiturasDoPainel>().VencimentoDoRestoAsync(futura);
        mantem!.VencimentoAtual.Should().Be(new DateOnly(2026, 11, 23), "20/11 é feriado e o vencimento gravado já é o dia útil");
        mantem.Sugerido.Should().Be(mantem.VencimentoAtual);
        mantem.Regra.Should().Be("Mantém o vencimento combinado");
        var quatorze = await a.Servico<ILeiturasDoPainel>().VencimentoDoRestoAsync(deHoje);
        quatorze!.Sugerido.Should().Be(new DateOnly(2026, 11, 26));
        quatorze.Saldo.Should().Be(1100m);
        quatorze.Regra.Should().Be("14 dias depois do recebimento, no dia útil");

        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(futura, banco, new DateOnly(2026, 11, 12), 500m))).Sucesso.Should().BeTrue();
        (await a.Servico<ILeiturasDoPainel>().VencimentoDoRestoAsync(futura)).Should().BeNull();
        (await a.Servico<ILeiturasDoPainel>().VencimentoDoRestoAsync(Guid.NewGuid())).Should().BeNull();
    }
}
