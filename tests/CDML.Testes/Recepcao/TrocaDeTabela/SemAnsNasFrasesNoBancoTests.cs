using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using static CDML.Testes.Recepcao.TrocaDeTabela.AcertoDaFormaNoBancoTests;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v114 (bloco 3, h): quando falta o preço na tabela da assistência (convênio sem ANS), a frase dizia "A tabela do particular não
/// tem preço…" e mandava a recepção ao lugar errado. Agora diz o nome da tabela certa. E o orçamento, que só oferecia os preços do
/// particular, oferece também os da assistência, com o nome dela. Cenário do cliente: convênio sem ANS, perfil Recepção da produção.
/// </summary>
public class SemAnsNasFrasesNoBancoTests
{
    [FatoComBanco]
    public async Task Sem_preco_na_tabela_do_convenio_sem_ans_o_balcao_diz_o_nome_dela()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await MarcarAsync(c, c.SemPreco);
        await ChegarAsync(c, id);
        (await LerAsync(a, id)).Should().Match<Agendamento>(x => x.ConvenioId == null && x.TabelaDoConvenioId == c.SemPreco);

        var cobranca = (await a.Servico<IServicoDoBalcao>().CobrancaAsync(id))!;

        cobranca.SemPreco.Should().StartWith("A tabela de Cartão Fictício Sem Preço não tem preço para consulta com Dra. Exemplo Delta.")
            .And.NotContain("tabela do particular");
        var semValor = await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(id, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 100m)], true, Guid.NewGuid()));
        semValor.Sucesso.Should().BeFalse();
        semValor.Mensagem.Should().StartWith("A tabela de Cartão Fictício Sem Preço não tem preço para este atendimento");
    }

    /// <summary>O particular puro continua com a frase da tabela do particular (prova de que o nome sai da tabela do atendimento).</summary>
    [FatoComBanco]
    public async Task O_nome_da_tabela_sai_do_atendimento_particular_ou_convenio_sem_ans()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var particular = await MarcarAsync(c, null, 11);
        var assistencia = await MarcarAsync(c, c.Assistencia, 10);
        var dados = a.Servico<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>();

        (await ContaDoAgendamento.TabelaDoAtendimentoAsync(dados, await LerAsync(a, particular), CancellationToken.None)).Should().Be("A tabela do particular");
        (await ContaDoAgendamento.TabelaDoAtendimentoAsync(dados, await LerAsync(a, assistencia), CancellationToken.None)).Should().Be("A tabela de Assistência Fictícia Delta");
    }

    [FatoComBanco]
    public async Task O_orcamento_oferece_os_precos_do_particular_e_os_do_convenio_sem_ans_com_o_nome_da_tabela()
    {
        var c = await CenarioAsync();
        await using var a = c.A;

        var precos = await a.Servico<IServicoDaRecepcaoV8A>().PrecosDoOrcamentoAsync();

        precos.Select(p => (p.Descricao, p.Tabela, p.Valor)).Should().BeEquivalentTo(new[]
        {
            ("Consulta em consultório", (string?)null, 280m),
            ("Consulta (assistência)", "Assistência Fictícia Delta", 173m),
            ("Consulta (cartão caro)", "Cartão Fictício Caro", 320m),
        }, o => o.WithStrictOrdering());
    }
}
