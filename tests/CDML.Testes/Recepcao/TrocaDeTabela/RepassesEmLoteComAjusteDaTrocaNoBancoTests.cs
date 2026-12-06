using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.TrocaDeTabela.AcertoDaFormaNoBancoTests;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// v115 (revisão do PR #24): o fechamento em lote convive com o repasse fechado da v114. O ajuste que a troca de forma lança no
/// mês seguinte (o repassado que sai) é lido pela prévia do lote e pelo fechamento individual do mesmo jeito: a prévia nunca diz
/// "pronto" para um valor que o fechamento recusa, e o lote nunca fecha um valor diferente do que a prévia mostrou. Dados fictícios.
/// </summary>
public class RepassesEmLoteComAjusteDaTrocaNoBancoTests
{
    [FatoComBanco]
    public async Task Ajuste_negativo_da_troca_no_mes_seguinte_a_previa_e_o_lote_dizem_o_mesmo_que_o_individual()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        ComoGestora(a);
        var regra = await a.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(c.Profissional, null, null, TipoDeRepasse.ValorFixo, 60m,
            BaseDoRepasse.Recebido, new DateOnly(2026, 1, 1), OrigemDaRegra.Particular));
        regra.Sucesso.Should().BeTrue(regra.Mensagem);
        ComoRecepcao(a);
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Dinheiro, 280m));
        ComoGestora(a);
        (await a.Servico<CDML.Aplicacao.Recepcao.IServicoDoAtendimento>().MarcarAtendidoAsync(id)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        var quemRecebe = await a.ContraparteAsync("Dra. Exemplo Delta", CDML.Dominio.Cadastros.TipoDeContraparte.Profissional);
        (await a.Servico<IServicoDeRepasses>().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 11, new DateOnly(2026, 12, 10), quemRecebe))).Sucesso.Should().BeTrue();
        ComoRecepcao(a);
        (await a.Servico<CDML.Aplicacao.Recepcao.IServicoDoAtendimento>().TrocarFormaAsync(id, c.Operadora, "Troca fictícia")).Sucesso.Should().BeTrue();
        ComoGestora(a);
        a.Relogio.Hoje = new DateOnly(2027, 1, 5);
        var repasses = a.Servico<IServicoDeRepasses>();

        var previa = await repasses.PreverLoteAsync(2026, 12);
        var resumo = await repasses.ResumirAsync(2026, 12);
        var individual = await repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 12, new DateOnly(2027, 1, 20), null));

        previa.Prontos.Should().BeEmpty("a prévia não chama de pronto o que o fechamento recusa");
        var fora = previa.DeFora.Should().ContainSingle().Subject;
        (fora.Motivo, fora.Valor).Should().Be((MotivoDeFicarForaDoLote.SemValor, -60m));
        fora.Frase.Should().Contain("O mês fica negativo").And.Contain("não há o que pagar");
        resumo.Profissionais.Single().Valor.Should().Be(-60m, "o lote lê o mesmo resumo da lista");
        individual.Sucesso.Should().BeFalse();
        individual.Mensagem.Should().Be("Não há valor de repasse a fechar neste mês.");

        var lote = await repasses.FecharEmLoteAsync(new PedidoDeFechamentoEmLote(2026, 12, new DateOnly(2027, 1, 20), [c.Profissional], Guid.NewGuid(),
            new Dictionary<Guid, decimal> { [c.Profissional] = -60m }));

        lote.Valor!.Itens.Single().Desfecho.Should().Be(DesfechoNoLote.Recusado, "o lote recusa o mesmo que o individual");
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync(f => f.Mes == 12)).Should().Be(0);
    }
}
