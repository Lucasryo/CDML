using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using static CDML.Testes.Recepcao.TrocaDeTabela.AcertoDaFormaNoBancoTests;

namespace CDML.Testes.Analise;

/// <summary>v114: a assistência (convênio sem ANS) tem linha própria e filtro próprio, e continua contando como particular.</summary>
public class AssistenciaNosRelatoriosNoBancoTests
{
    [FatoComBanco]
    public async Task A_assistencia_tem_a_propria_linha_e_o_proprio_filtro_e_entra_no_particular()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        ComoRecepcao(a);
        var particular = await MarcarAsync(c, null, hora: 10);
        var daAssistencia = await MarcarAsync(c, c.Assistencia, hora: 11);
        foreach (var id in new[] { particular, daAssistencia })
        {
            await ChegarAsync(c, id);
            (await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(id)).Sucesso.Should().BeTrue();
        }

        ComoGestora(a);
        var central = a.Servico<ICentralDeRelatorios>();
        Task<RelatorioPronto> MontarAsync(TipoDeRelatorio tipo, PagamentoDoRelatorio pagamento = PagamentoDoRelatorio.Todos) =>
            central.GerarAsync(new PedidoDeRelatorio(tipo, Hoje, Hoje, Pagamento: pagamento));

        List<string> Primeiras(RelatorioPronto r, string tabela) => r.Tabelas.Single(t => t.Titulo == tabela).Linhas.Select(l => l[0]?.ToString() ?? string.Empty).ToList();

        Primeiras(await MontarAsync(TipoDeRelatorio.Atendimentos), "Por tipo").Should().Contain("Particular").And.HaveCount(2);
        Primeiras(await MontarAsync(TipoDeRelatorio.ReceitaPrevista), "Por quem paga").Should().Contain("Particular").And.HaveCount(2);
        foreach (var pagamento in new[] { (PagamentoDoRelatorio.Todos, 2), (PagamentoDoRelatorio.Particular, 2), (PagamentoDoRelatorio.Assistencia, 1), (PagamentoDoRelatorio.Convenio, 0) })
        {
            var r = await MontarAsync(TipoDeRelatorio.Atendimentos, pagamento.Item1);
            Convert.ToInt32(r.Numeros.Single(n => n.Rotulo == "Atendidos").Valor, System.Globalization.CultureInfo.InvariantCulture).Should().Be(pagamento.Item2, pagamento.Item1.ToString());
        }
    }
}
