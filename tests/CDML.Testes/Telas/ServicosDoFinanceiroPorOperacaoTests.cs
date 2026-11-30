using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Estoque;
using CDML.Web;
using CDML.Web.Ligacoes;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v98 (robô da Qualidade no sistema de verdade): /relatorios/imprimir falhava com "The reader is closed". A tela injetava a
/// central de relatórios (e o Estoque, o serviço de estoque) registrados no CIRCUITO: um DbContext para a tela inteira, fora do
/// PorOperacao e do teto de leituras. Com o registro das telas, os dois chegam à tela pelo PorOperacao (um escopo por chamada).
/// </summary>
public sealed class ServicosDoFinanceiroPorOperacaoTests
{
    /// <summary>O que a tela recebe: o último registro do contrato, depois do motor e do registro das telas (como no Program).</summary>
    private static object? NaTela<T>()
    {
        var servicos = new ServiceCollection();
        servicos.AddFinanceiro();
        servicos.AddAnalise();
        servicos.AddTelas();
        var registro = servicos.Last(d => d.ServiceType == typeof(T));
        using var raiz = new ServiceCollection().BuildServiceProvider();
        return registro.ImplementationFactory is { } fabrica ? fabrica(raiz) : registro.ImplementationType;
    }

    [Fact]
    public void A_central_de_relatorios_e_o_estoque_chegam_a_tela_um_escopo_por_chamada()
    {
        NaTela<ICentralDeRelatorios>().Should().BeAssignableTo<OperacaoNoProprioEscopo<ICentralDeRelatorios, CentralDeRelatorios>>();
        NaTela<IServicoDeEstoque>().Should().BeAssignableTo<OperacaoNoProprioEscopo<IServicoDeEstoque, ServicoDeEstoque>>();
    }
}
