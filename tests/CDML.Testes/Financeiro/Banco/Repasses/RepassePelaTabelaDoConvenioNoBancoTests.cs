using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using static CDML.Testes.Recepcao.TrocaDeTabela.AcertoDaFormaNoBancoTests;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// v114 (bloco 3, f): a regra de repasse cadastrada para a assistência (convênio sem ANS) era aceita e nunca se aplicava: o
/// atendimento pela tabela dela é particular no dinheiro (ConvenioId nulo + TabelaDoConvenioId) e o profissional recebia pela regra
/// do particular, sem aviso. Agora a regra vale pela tabela do atendimento. Cenário do cliente: convênio principal sem ANS, perfil
/// Recepção com as permissões da produção, atendimento pago e atendido.
/// </summary>
public class RepassePelaTabelaDoConvenioNoBancoTests
{
    private static async Task<Guid> PagoEAtendidoAsync(Cenario c, Guid? convenio, int hora, decimal valor)
    {
        ComoRecepcao(c.A);
        var id = await MarcarAsync(c, convenio, hora);
        await ChegarAsync(c, id);
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Dinheiro, valor));
        ComoGestora(c.A);
        var atendido = await c.A.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(id);
        atendido.Sucesso.Should().BeTrue(atendido.Mensagem);
        return id;
    }

    private static async Task RegraAsync(Cenario c, Guid? convenio, decimal percentual)
    {
        ComoGestora(c.A);
        var r = await c.A.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(c.Profissional, convenio, null, TipoDeRepasse.Percentual, percentual,
            BaseDoRepasse.Recebido, new DateOnly(2026, 1, 1), convenio is null ? OrigemDaRegra.Particular : OrigemDaRegra.Convenio));
        r.Sucesso.Should().BeTrue(r.Mensagem);
    }

    [FatoComBanco]
    public async Task A_regra_da_assistencia_vale_para_o_atendimento_pela_tabela_dela_e_a_do_particular_para_os_outros()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await RegraAsync(c, null, 50m);
        await RegraAsync(c, c.Assistencia, 30m);
        await RegraAsync(c, c.Operadora, 10m);
        var daAssistencia = await PagoEAtendidoAsync(c, c.Assistencia, 10, 173m);
        var doParticular = await PagoEAtendidoAsync(c, null, 11, 280m);
        var doCartao = await PagoEAtendidoAsync(c, c.Caro, 12, 320m);
        (await LerAsync(a, daAssistencia)).Should().Match<Agendamento>(x => x.ConvenioId == null && x.TabelaDoConvenioId == c.Assistencia, "sem ANS: particular com a tabela");

        ComoGestora(a);
        var previa = (await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(c.Profissional, 2026, 11))!;

        var linhas = previa.Producao.Where(l => l.Origem == OrigemDaProducao.Particular).ToDictionary(l => l.AgendamentoId!.Value);
        (linhas[daAssistencia].ValorBase, linhas[daAssistencia].Valor, linhas[daAssistencia].Regra).Should().Be((173m, 51.90m, "30% do líquido pela regra do convênio"));
        (linhas[doParticular].ValorBase, linhas[doParticular].Valor).Should().Be((280m, 140m), "sem tabela de convênio: a regra do particular");
        (linhas[doCartao].ValorBase, linhas[doCartao].Valor).Should().Be((320m, 160m), "o cartão não tem regra própria: vale a do particular; a de outro convênio fica de fora");
        previa.ParticularDeFora.Should().BeEmpty();
    }

    /// <summary>Prova negativa: só com a regra da assistência, o particular puro continua "sem regra" (a regra não vaza para ele).</summary>
    [FatoComBanco]
    public async Task So_com_a_regra_da_assistencia_o_particular_puro_fica_de_fora_sem_regra()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await RegraAsync(c, c.Assistencia, 30m);
        var daAssistencia = await PagoEAtendidoAsync(c, c.Assistencia, 10, 173m);
        await PagoEAtendidoAsync(c, null, 11, 280m);

        ComoGestora(a);
        var previa = (await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(c.Profissional, 2026, 11))!;

        previa.Producao.Where(l => l.Origem == OrigemDaProducao.Particular).Should().ContainSingle()
            .Which.Should().Match<LinhaDaProducao>(l => l.AgendamentoId == daAssistencia && l.Valor == 51.90m);
        previa.ParticularDeFora.Should().ContainSingle(f => f.MotivoDoParticular == MotivoDoParticularDeFora.SemRegra, "o particular de 280 não tem regra");
    }
}
