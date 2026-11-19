using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>O lançamento preenchido pela última conta da contraparte e as contrapartes recentes no topo da escolha.</summary>
public class LeiturasDoLancamentoTests
{
    [FatoComBanco]
    public async Task Ultima_conta_do_credor_traz_categoria_centro_valor_forma_e_conta_e_nunca_e_palpite()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var material = await a.CategoriaAsync("7.01");
        var centro = (await a.Servico<IServicoDeCadastrosFinanceiros>().CriarCentroDeCustoAsync(new DadosDoCentroDeCusto("", "Unidade Centro"))).Valor;
        var pix = (await a.Servico<IServicoDeCadastrosFinanceiros>().ListarFormasDePagamentoAsync()).Single(f => f.Nome == "Pix").Id;
        var fornecedor = await a.ContraparteAsync("Fornecedor Fictício de Luvas", TipoDeContraparte.Fornecedor);
        var semHistorico = await a.ContraparteAsync("Fornecedor Sem Conta", TipoDeContraparte.Fornecedor);
        var leituras = a.Servico<ILeiturasDoLancamento>();

        (await leituras.UltimaContaAsync(semHistorico, NaturezaDoTitulo.Pagar)).Should().BeNull("sem histórico, nada vem preenchido");

        var (_, primeira) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Luvas de outubro", null, material, new DateOnly(2026, 10, 1),
            [new ParcelaInformada(300m, new DateOnly(2026, 10, 10))], [new ParteDoRateio(centro, 100m)]));
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(primeira, banco, new DateOnly(2026, 10, 10), 300m, FormaDePagamentoId: pix))).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = a.Relogio.Hoje.AddDays(1);
        var (segunda, _) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Luvas de novembro", null, material, new DateOnly(2026, 11, 1),
            [new ParcelaInformada(160m, new DateOnly(2026, 11, 10)), new ParcelaInformada(160m, new DateOnly(2026, 12, 10))], [new ParteDoRateio(centro, 100m)]));

        var u = await leituras.UltimaContaAsync(fornecedor, NaturezaDoTitulo.Pagar);
        u.Should().NotBeNull();
        u!.Descricao.Should().Be("Luvas de novembro", "vale a conta lançada por último");
        u.ValorTotal.Should().Be(320m);
        u.Parcelas.Should().Be(2);
        u.CategoriaId.Should().Be(material);
        u.CentroDeCustoId.Should().Be(centro);
        u.FormaDePagamentoId.Should().Be(pix, "a forma vem do último pagamento vivo a este credor");
        u.ContaFinanceiraId.Should().Be(banco);
        (await leituras.UltimaContaAsync(fornecedor, NaturezaDoTitulo.Receber)).Should().BeNull("a natureza separa: pagar não preenche receber");

        // Conta cancelada não conta: volta a de outubro.
        (await a.Servico<IServicoDeTitulos>().CancelarAsync(segunda, "Lançada em dobro")).Sucesso.Should().BeTrue();
        (await leituras.UltimaContaAsync(fornecedor, NaturezaDoTitulo.Pagar))!.Descricao.Should().Be("Luvas de outubro");

        // Cadastro desativado volta nulo: a pessoa escolhe.
        (await a.Servico<IServicoDeCadastrosFinanceiros>().DefinirCentroDeCustoAtivoAsync(centro, false)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeCadastrosFinanceiros>().DefinirFormaDePagamentoAtivaAsync(pix, false)).Sucesso.Should().BeTrue();
        var depois = await leituras.UltimaContaAsync(fornecedor, NaturezaDoTitulo.Pagar);
        depois!.CentroDeCustoId.Should().BeNull("centro desativado não volta preenchido");
        depois.FormaDePagamentoId.Should().BeNull("forma desativada não volta preenchida");
        depois.CategoriaId.Should().Be(material);
    }

    [FatoComBanco]
    public async Task Recentes_vem_da_conta_mais_nova_para_a_mais_antiga_sem_repetir_e_sem_canceladas()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var material = await a.CategoriaAsync("7.01");
        var luvas = await a.ContraparteAsync("Fornecedor Fictício de Luvas", TipoDeContraparte.Fornecedor);
        var papel = await a.ContraparteAsync("Papelaria Fictícia", TipoDeContraparte.Fornecedor);
        var agua = await a.ContraparteAsync("Água Fictícia", TipoDeContraparte.Fornecedor);
        var leituras = a.Servico<ILeiturasDoLancamento>();

        (await leituras.ContrapartesRecentesAsync(NaturezaDoTitulo.Pagar, 5)).Should().BeEmpty("sem contas, ninguém é recente");

        Task Lancar(Guid quem, string o) => a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, quem, o, null, material, new DateOnly(2026, 11, 1),
            [new ParcelaInformada(10m, new DateOnly(2026, 11, 20))]));
        await Lancar(luvas, "Primeira");
        a.Relogio.Hoje = a.Relogio.Hoje.AddDays(1);
        await Lancar(papel, "Segunda");
        a.Relogio.Hoje = a.Relogio.Hoje.AddDays(1);
        await Lancar(luvas, "Terceira");
        a.Relogio.Hoje = a.Relogio.Hoje.AddDays(1);
        var (cancelada, _) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, agua, "Quarta", null, material, new DateOnly(2026, 11, 1),
            [new ParcelaInformada(10m, new DateOnly(2026, 11, 20))]));
        (await a.Servico<IServicoDeTitulos>().CancelarAsync(cancelada, "Errada")).Sucesso.Should().BeTrue();

        (await leituras.ContrapartesRecentesAsync(NaturezaDoTitulo.Pagar, 5)).Should().Equal(luvas, papel);
        (await leituras.ContrapartesRecentesAsync(NaturezaDoTitulo.Pagar, 1)).Should().Equal(luvas);
        (await leituras.ContrapartesRecentesAsync(NaturezaDoTitulo.Receber, 5)).Should().BeEmpty();
    }
}
