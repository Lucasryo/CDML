using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro.Contas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Financeiro.ContaParecida;

/// <summary>
/// v118 (achado A5 da Qualidade): a conta a pagar em dobro era aceita sem aviso. A leitura acha a de mesmo fornecedor, valor e
/// vencimento (também a parcelada, pelo total) e só ela; o lançamento continua aceito.
/// </summary>
public class ContaParecidaNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 16);

    [FatoComBanco]
    public async Task Acha_a_conta_de_mesmo_fornecedor_valor_e_vencimento_e_nao_barra_o_lancamento()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        a.Usuario.EntrarComoGestor();
        await a.PlanoInicialAsync();
        var categoria = await a.CategoriaAsync("8.99");
        var contas = a.Servico<IServicoDasContasSimples>();

        async Task<Guid> QuemAsync(string nome)
        {
            var r = await a.Servico<IServicoDeContrapartes>().CriarAsync(new DadosDaContraparte(TipoDeContraparte.Fornecedor, nome, null, null, null, null, null, null, null));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor;
        }

        var energia = await QuemAsync("Energia Exemplo");
        var outro = await QuemAsync("Papelaria Exemplo");
        var venc = Hoje.AddDays(3); // quinta, dia útil
        (await contas.ParecidaAsync(energia, 480m, venc)).Should().BeNull();
        var conta = new ContaNova(NaturezaDoTitulo.Pagar, energia, 480m, venc, categoria, 1, "Fatura fictícia", "NF 10");
        (await contas.CriarAsync(conta)).Sucesso.Should().BeTrue();

        (await contas.ParecidaAsync(energia, 480m, venc)).Should().Be(new CDML.Aplicacao.Financeiro.Contas.ContaParecida("Fatura fictícia", "NF 10", 480m, venc, false));
        (await contas.ParecidaAsync(energia, 481m, venc)).Should().BeNull("outro valor");
        (await contas.ParecidaAsync(energia, 480m, venc.AddMonths(1))).Should().BeNull("a do mês que vem não é a mesma");
        (await contas.ParecidaAsync(outro, 480m, venc)).Should().BeNull("outro fornecedor");
        (await contas.CriarAsync(conta with { ChaveDeIdempotencia = Guid.NewGuid(), Documento = null })).Sucesso.Should().BeTrue("avisa, não barra");

        (await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Pagar, outro, 300m, venc, categoria, 3, "Compra em 3 vezes"))).Sucesso.Should().BeTrue();
        (await contas.ParecidaAsync(outro, 300m, venc))!.Valor.Should().Be(100m, "a parcelada é achada pelo total");
        (await contas.ParecidaAsync(outro, 100m, venc)).Should().NotBeNull("e pela parcela do mesmo vencimento");

        // Vencimento num sábado: a conta grava o dia útil seguinte, e digitar o sábado de novo ainda a acha.
        var sabado = Hoje.AddDays(12);
        (await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Pagar, energia, 77m, sabado, categoria, 1, "Vence no sábado"))).Sucesso.Should().BeTrue();
        (await contas.ParecidaAsync(energia, 77m, sabado))!.Vencimento.Should().Be(sabado.AddDays(2));

        a.Usuario.Entrar("Pessoa Sem Permissão", []);
        (await contas.ParecidaAsync(energia, 480m, venc)).Should().BeNull("quem não lança não lê");
    }
}
