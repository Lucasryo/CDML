using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

public class LeiturasDoPainelV5bTests
{
    [FatoComBanco]
    public async Task Variacao_do_saldo_rosca_por_origem_e_totais_dos_chips_batem_com_a_lista()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var consulta = await a.CategoriaAsync("1.01");
        var convenioCat = await a.CategoriaAsync("1.03");
        var ana = await a.ContraparteAsync("Ana Teste Ferreira");
        var carlos = await a.ContraparteAsync("Carlos Teste Silva");
        var maria = await a.ContraparteAsync("Maria Teste Quitada");
        var alfa = await a.ContraparteAsync("Convênio Alfa Saúde", TipoDeContraparte.Convenio);
        var beta = await a.ContraparteAsync("Convênio Beta Saúde", TipoDeContraparte.Convenio);
        var fornecedor = await a.ContraparteAsync("Fornecedor Exemplo", TipoDeContraparte.Fornecedor);
        NovoTitulo Receber(Guid quem, Guid cat, decimal valor, DateOnly venc) => new(NaturezaDoTitulo.Receber, quem, "Atendimento", null, cat, new DateOnly(2026, 11, 1), [new ParcelaInformada(valor, venc)]);
        var (_, pAna) = await a.TituloAsync(Receber(ana, consulta, 1000m, new DateOnly(2026, 11, 5)));
        await a.TituloAsync(Receber(carlos, consulta, 300m, new DateOnly(2026, 11, 12)));
        var (_, pMaria) = await a.TituloAsync(Receber(maria, consulta, 150m, new DateOnly(2026, 11, 10)));
        await a.TituloAsync(Receber(alfa, convenioCat, 5000m, new DateOnly(2026, 10, 20)));
        await a.TituloAsync(Receber(beta, convenioCat, 2000m, new DateOnly(2026, 11, 25)));
        var (_, pFornecedor) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Material", null, await a.CategoriaAsync("7.01"), new DateOnly(2026, 11, 1), [new ParcelaInformada(80m, new DateOnly(2026, 11, 12))]));
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(pAna, banco, new DateOnly(2026, 11, 5), 400m))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(pMaria, banco, new DateOnly(2026, 11, 10), 150m))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(pFornecedor, banco, new DateOnly(2026, 11, 12), 80m))).Sucesso.Should().BeTrue();

        // 1. Variação do saldo no período = entradas − saídas, igual à mudança real do saldo nas contas.
        var mes = await a.Servico<ILeiturasDoPainel>().ResumoDoPeriodoAsync(PeriodoDoPainel.MesAtual);
        mes.VariacaoDoSaldo.Should().Be(470m);
        var saldos = await a.Servico<ILeiturasDoPainel>().SaldosPorContaAsync();
        saldos.Total.Should().Be(1000m + mes.VariacaoDoSaldo, "o saldo começou o mês em R$ 1.000,00");
        (await a.Servico<ILeiturasDoPainel>().ResumoDoPeriodoAsync(PeriodoDoPainel.Hoje)).VariacaoDoSaldo.Should().Be(-80m);

        // 2. Rosca: particular junto, cada convênio separado; total e quantidade no centro.
        var rosca = await a.Servico<ILeiturasDoPainel>().AReceberPorOrigemAsync();
        rosca.Total.Should().Be(new TotalComQuantidade(7900m, 4, new DateOnly(2026, 10, 20)));
        rosca.Fatias.Select(f => (f.Origem, f.Nome, f.Valor, f.Quantidade, f.TemVencido)).Should().Equal(
            (OrigemDoRecebivel.Convenio, "Convênio Alfa Saúde", 5000m, 1, true),
            (OrigemDoRecebivel.Convenio, "Convênio Beta Saúde", 2000m, 1, false),
            (OrigemDoRecebivel.Particular, "Particular", 900m, 2, false));   // v115: paciente nunca está vencido
        rosca.Fatias.Select(f => (f.Vencido, f.VencidoDesde)).Should().Equal(new (decimal, DateOnly?)[] { (5000m, new DateOnly(2026, 10, 20)), (0m, null), (0m, null) },
            "o vencido de cada fatia é o saldo das parcelas que venceram antes de hoje, com a data da mais antiga; quem está em dia não tem data, e o que vence hoje não está vencido");
        rosca.Fatias[0].ConvenioId.Should().Be(alfa);
        rosca.Fatias[2].ConvenioId.Should().BeNull();

        // 3. Chips com valor, mesmo filtro e mesma contagem da lista.
        var filtro = new FiltroDeTitulos(NaturezaDoTitulo.Receber);
        var totais = await a.Servico<ILeiturasDoPainel>().TotaisPorSituacaoAsync(filtro);
        totais.EmAberto.Should().Be(new TotalComQuantidade(7900m, 4, new DateOnly(2026, 10, 20)));
        (totais.Vencidos.Valor, totais.Vencidos.Quantidade).Should().Be((5000m, 1), "v115: só o convênio fica vencido");
        (totais.VenceHoje.Valor, totais.VenceHoje.Quantidade).Should().Be((300m, 1));
        (totais.EmParte.Valor, totais.EmParte.Quantidade).Should().Be((600m, 1));
        (totais.Quitados.Valor, totais.Quitados.Quantidade).Should().Be((150m, 1));
        var lista = await a.Servico<IConsultasDoFinanceiro>().ListarTitulosAsync(filtro);
        (lista.Contadores.EmAberto, lista.Contadores.Vencidos, lista.Contadores.EmParte, lista.Contadores.Quitados)
            .Should().Be((totais.EmAberto.Quantidade, totais.Vencidos.Quantidade, totais.EmParte.Quantidade, totais.Quitados.Quantidade));
        lista.SaldoDoFiltro.Should().Be(totais.EmAberto.Valor);
        var pacientes = await a.Servico<ILeiturasDoPainel>().TotaisPorSituacaoAsync(filtro with { TipoDeContraparte = TipoDeContraparte.Paciente, Situacao = SituacaoNoFiltro.Quitados });
        (pacientes.EmAberto.Valor, pacientes.EmAberto.Quantidade).Should().Be((900m, 2), "a situação do filtro é ignorada; o tipo vale");
    }
}
