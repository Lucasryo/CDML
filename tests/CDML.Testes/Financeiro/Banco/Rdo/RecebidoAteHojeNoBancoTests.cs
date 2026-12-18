using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Analise.Gestao;
using CDML.Aplicacao.Analise.Metas;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Analise;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// v122 (R2-1 e R2-7, teste de uso da R2): o "Recebido no mês" tinha três valores (Início e meta dos Indicadores; RDO, Metas e
/// Resultado; tabela dos Indicadores e Produção). Mês fictício de novembro, hoje 12/11/2026, a mesma profissional:
/// <list type="bullet">
/// <item>11h: PIX 350 no balcão.</item>
/// <item>14h: PIX 350 no balcão; o Financeiro estorna o PIX com data de amanhã (o lançamento à frente).</item>
/// <item>Um atendimento de outubro, a conta dele recebida hoje pelo Financeiro (R$ 350, fora do balcão).</item>
/// </list>
/// Até hoje entrou 350 + 350 + 350 = 1.050, em todas as portas; a profissional tem 1.050 nos Indicadores e na Produção, como no RDO.
/// O saldo em contas do Início é o "Saldo hoje" da Projeção: o estorno de amanhã ainda não saiu.
/// </summary>
public class RecebidoAteHojeNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly (DateOnly Inicio, DateOnly Fim) Novembro = (new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));

    [FatoComBanco]
    public async Task O_recebido_do_mes_para_em_hoje_e_cada_profissional_tem_o_recebido_do_rdo_em_todas_as_portas()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        var ag14 = await AtendimentoAsync(a, c.Profissional, c.Paciente, 14);
        var deOutubro = await AtendimentoAsync(a, c.Profissional, c.Paciente, 16);

        (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)))).Sucesso.Should().BeTrue();
        var r14 = await balcao.ReceberAsync(Pagamento(ag14, new ParteInformada(FormaNoBalcao.Pix, 350m)));
        r14.Sucesso.Should().BeTrue(r14.Mensagem);

        a.Usuario.EntrarComoGestor();
        var banco = a.Banco();
        // O atendimento de outubro: a conta nasceu na chegada; o Financeiro recebe hoje, por Contas a receber.
        await banco.Set<Agendamento>().Where(x => x.Id == deOutubro).ExecuteUpdateAsync(u => u.SetProperty(x => x.Data, new DateOnly(2026, 10, 20)));
        var parcela = await banco.Set<Titulo>().Where(t => t.ChaveDeOrigem == ServicoDoBalcao.ChaveDoAtendimento(deOutubro) && t.CanceladoEm == null)
            .SelectMany(t => t.Parcelas).Select(p => p.Id).SingleAsync();
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, c.Banco, Hoje, 350m))).Sucesso.Should().BeTrue();

        // O estorno do PIX das 14h, lançado com data de amanhã.
        var doPix = await banco.Set<RecebimentoNoBalcao>().Where(r => r.Id == r14.Valor!.RecebimentoId).SelectMany(r => r.Partes).Select(p => p.MovimentoId).SingleAsync();
        (await a.Servico<IServicoDeMovimentos>().EstornarAsync(doPix, "Pix em duplicidade (fictício)")).Sucesso.Should().BeTrue();
        await banco.Set<Movimento>().Where(m => m.EstornoDeId == doPix).ExecuteUpdateAsync(u => u.SetProperty(m => m.Data, Hoje.AddDays(1)));

        const decimal ateHoje = 1050m;
        var serie = await a.Servico<ILeiturasDoPainel>().SerieAsync(Novembro.Inicio, Novembro.Fim);
        serie.TotalRecebido.Should().Be(700m, "prova de que o cenário tem o lançamento à frente: o mês inteiro desconta o estorno de amanhã");

        // 1. Início ("Entrou em novembro") e a receita sobre a meta dos Indicadores.
        (await a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync()).EntradasNoMes.Should().Be(ateHoje, "o Início para em hoje");
        serie.RecebidoAteHoje.Should().Be(ateHoje, "o Entrou dos Indicadores");
        (await a.Servico<IServicoDeMetas>().ReceitaSobreAMetaAsync(TipoDeMeta.Mensal)).Realizado.Should().Be(ateHoje, "o cartão Receita sobre a meta");

        // 2. RDO, Metas da clínica e Resultado.
        var rdo = await a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Novembro.Inicio, Novembro.Fim));
        rdo.Numeros.Single(n => n.Rotulo == "Recebido").Valor.Should().Be(ateHoje, "o Total recebido do RDO");
        (await a.Servico<IMetasDaClinica>().PainelAsync()).Linhas.Single(l => l.Indicador == IndicadorDaMeta.Receita).Atual.Should().Be(ateHoje);
        (await a.Servico<IResultadoEProjecao>().ResultadoAsync(Novembro.Inicio, Hoje)).Atual.Recebido.Should().Be(ateHoje, "o Recebido do Resultado do mês");

        // 3. Por profissional: a tabela dos Indicadores e a Produção da Gestão leem o que o RDO atribui (balcão + conta baixada pelo Financeiro).
        var producaoDoRdo = rdo.Tabelas.Single(t => t.Titulo == "Produção por profissional");
        var colunaDoRecebido = producaoDoRdo.Colunas.Select((col, n) => (col, n)).Single(x => x.col.Rotulo == "Mês: recebido").n;
        // Uma profissional só: a linha dela é a única da tabela (sem venda de pacote, outra entrada nem ajuste do caixa).
        var noRdo = producaoDoRdo.Linhas.Should().ContainSingle().Subject[colunaDoRecebido];
        (noRdo is CelulaTipada celula ? celula.Valor : noRdo).Should().Be(ateHoje, "o recebido dela no RDO");
        var indicadores = await a.Servico<ILeiturasDoParticular>().IndicadoresAsync(Novembro.Inicio, Novembro.Fim);
        indicadores.PorProfissional.Single(p => p.ProfissionalId == c.Profissional).Recebido.Should().Be(ateHoje, "a tabela Atendimentos particulares dos Indicadores");
        var producao = await a.Servico<IProducaoEAgenda>().ProducaoAsync(new FiltroDaGestao(Novembro.Inicio, Hoje));
        producao.Profissionais.Single(p => p.ProfissionalId == c.Profissional).Recebido.Should().Be(ateHoje, "a coluna Recebido de Produção e agenda");

        // 4. R2-7: o saldo em contas do Início é o "Saldo hoje" da Projeção (o estorno de amanhã ainda não saiu).
        var projecao = await a.Servico<IResultadoEProjecao>().ProjecaoAsync(30);
        (await a.Servico<ILeiturasDoPainel>().SaldosPorContaAsync()).Total.Should().Be(projecao.SaldoHoje);
        (await a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync()).Contas.Sum(x => x.Saldo).Should().Be(projecao.SaldoHoje);
        var tudo = await banco.Set<Movimento>().SumAsync(m => m.Valor) + await banco.Set<ContaFinanceira>().SumAsync(x => x.SaldoInicial);
        projecao.SaldoHoje.Should().Be(tudo + 350m, "prova negativa: com o estorno de amanhã, o saldo seria R$ 350,00 menor");
    }
}
