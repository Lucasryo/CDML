using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.TrocaDeAtendimentoNoBancoTests;

namespace CDML.Testes.Recepcao.CorrecaoDoAtendimentoNoBanco;

/// <summary>
/// v120: as travas do repasse fechado, num PostgreSQL de verdade com dados fictícios. O atendimento que está no repasse de outro
/// médico fica de fora sem derrubar o resto; o fechamento que teve item abatido depois só reabre depois do posterior; e o dia
/// negativo diz por que não fecha.
/// </summary>
public partial class ContaNaCorrecaoNoBancoTests
{
    [FatoComBanco]
    public async Task O_atendimento_no_repasse_do_medico_errado_fica_de_fora_e_passa_ao_certo_quando_reabre()
    {
        var (c, certo) = await DoisMedicosComRegraAsync();
        await using var a = c.A;
        var repasses = a.Servico<IServicoDeRepasses>();
        var doErrado = await PagoAsync(c);
        await AtendidoAsync(c, doErrado);
        var doCerto = await OutroAtendimentoAsync(c, 10);
        await CorrigirAsync(c, Medico(c, doCerto, c.Profissional, certo));
        var errado = await FecharDoDiaAsync(c, c.Profissional);
        (await TotalVigenteAsync(c, c.Profissional)).Should().Be(60m);

        await CorrigirAsync(c, Medico(c, doErrado, c.Profissional, certo));

        var previa = (await repasses.CalcularPreviaDoDiaAsync(certo, Hoje))!;
        (previa.Total, previa.Impedimento).Should().Be((50m, (string?)null), "o resto fecha");
        previa.DeFora.Should().ContainSingle().Which.Frase.Should().EndWith(
            $"Este atendimento está no repasse de {await NomeAsync(c, c.Profissional)} fechado em 12/11/2026. Reabra aquele fechamento para ele passar para Dr. Exemplo Certo.");
        await FecharDoDiaAsync(c, certo);
        (await TotalVigenteAsync(c, certo)).Should().Be(50m);

        var reaberto = await repasses.EstornarFechamentoAsync(errado, "Atendimento era de outro médico (fictício)");
        reaberto.Sucesso.Should().BeTrue(reaberto.Mensagem);
        (await a.Banco().Set<AjusteDeRepasse>().AsNoTracking().SingleAsync()).CanceladoEm.Should().NotBeNull("o desconto saía do que deixou de estar pago");

        (await repasses.CalcularPreviaDoDiaAsync(certo, Hoje))!.DeFora.Should().BeEmpty();
        await FecharDoDiaAsync(c, certo);
        (await TotalVigenteAsync(c, certo), await TotalVigenteAsync(c, c.Profissional)).Should().Be((100m, 0m), "cada atendimento uma vez só");
        (await repasses.CalcularPreviaDoDiaAsync(c.Profissional, Hoje))!.Total.Should().Be(0m);
    }

    [FatoComBanco]
    public async Task O_fechamento_com_item_abatido_no_dia_seguinte_so_reabre_depois_do_posterior()
    {
        var (c, _) = await DoisMedicosComRegraAsync();
        await using var a = c.A;
        var repasses = a.Servico<IServicoDeRepasses>();
        var primeiro = await PagoAsync(c);
        await AtendidoAsync(c, primeiro);
        var original = await FecharDoDiaAsync(c, c.Profissional);
        var recebimento = await a.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(r => r.AgendamentoId == primeiro);
        (await a.Servico<IServicoDoBalcao>().EstornarAsync(recebimento.Id, "Estorno fictício")).Sucesso.Should().BeTrue();

        const string Negativo = "O dia ficou negativo (estorno maior que o recebido) e entra no fechamento do mês.";
        var negativo = (await repasses.CalcularPreviaDoDiaAsync(c.Profissional, Hoje))!;
        (negativo.Total, negativo.Impedimento).Should().Be((-60m, Negativo));
        var recusado = await repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(c.Profissional, Hoje, Hoje));
        (recusado.Sucesso, recusado.Mensagem).Should().Be((false, Negativo));

        await OutroAtendimentoAsync(c, 10);
        await OutroAtendimentoAsync(c, 11);
        var posterior = await FecharDoDiaAsync(c, c.Profissional);

        var bloqueado = await repasses.EstornarFechamentoAsync(original, "Reabrir o original (fictício)");
        bloqueado.Sucesso.Should().BeFalse();
        bloqueado.Mensagem.Should().MatchRegex(@"^Reabra antes o fechamento de 12/11/2026 feito por Renata Gestora em \d{2}/\d{2}/\d{4} às \d{2}:\d{2}: ele descontou um atendimento deste\.$");
        (await TotalVigenteAsync(c, c.Profissional)).Should().Be(120m, "o bloqueio não grava nada");

        (await repasses.EstornarFechamentoAsync(posterior, "Reabrir o posterior (fictício)")).Sucesso.Should().BeTrue();
        var agora = await repasses.EstornarFechamentoAsync(original, "Reabrir o original (fictício)");
        agora.Sucesso.Should().BeTrue(agora.Mensagem);
        await FecharDoDiaAsync(c, c.Profissional);
        (await TotalVigenteAsync(c, c.Profissional)).Should().Be(120m, "os dois atendimentos que valem, sem o estornado e sem desconto dele");
    }

    [FatoComBanco]
    public async Task O_desconto_do_medico_errado_ja_fechado_no_mes_segura_a_reabertura_do_original()
    {
        var (c, certo) = await DoisMedicosComRegraAsync();
        await using var a = c.A;
        var repasses = a.Servico<IServicoDeRepasses>();
        var ag = await PagoAsync(c);
        await AtendidoAsync(c, ag);
        var original = await FecharDoDiaAsync(c, c.Profissional);
        await CorrigirAsync(c, Medico(c, ag, c.Profissional, certo));
        Gestora(c);
        var mais = await repasses.IncluirAjusteAsync(new NovoAjusteDeRepasse(c.Profissional, 2026, 11, 100m, "Plantão fictício"));
        mais.Sucesso.Should().BeTrue(mais.Mensagem);
        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        Gestora(c);
        var mes = await repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 11, new DateOnly(2026, 12, 10)));
        mes.Sucesso.Should().BeTrue(mes.Mensagem);

        var bloqueado = await repasses.EstornarFechamentoAsync(original, "Reabrir o original (fictício)");
        bloqueado.Sucesso.Should().BeFalse();
        bloqueado.Mensagem.Should().MatchRegex(@"^Reabra antes o fechamento de novembro de 2026 feito por Renata Gestora em \d{2}/\d{2}/\d{4} às \d{2}:\d{2}: ele descontou um atendimento deste\.$");

        (await repasses.EstornarFechamentoAsync(mes.Valor, "Reabrir o mês (fictício)")).Sucesso.Should().BeTrue();
        var agora = await repasses.EstornarFechamentoAsync(original, "Reabrir o original (fictício)");
        agora.Sucesso.Should().BeTrue(agora.Mensagem);

        var doErrado = (await repasses.CalcularPreviaAsync(c.Profissional, 2026, 11))!;
        (doErrado.TotalDoParticular + doErrado.TotalDeAjustes).Should().Be(100m, "só o plantão: o atendimento saiu e o desconto dele também");
        var doCerto = await repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(certo, 2026, 11, new DateOnly(2026, 12, 10)));
        doCerto.Sucesso.Should().BeTrue(doCerto.Mensagem);
        (await TotalVigenteAsync(c, certo)).Should().Be(50m);
    }

    /// <summary>O médico do cenário ganha R$ 60 pela "consulta com preventivo"; o outro, R$ 50.</summary>
    private static async Task<(Cenario C, Guid Certo)> DoisMedicosComRegraAsync()
    {
        var c = await CenarioAsync();
        var certo = await OutroMedicoAsync(c, 250m);
        Gestora(c);
        var repasses = c.A.Servico<IServicoDeRepasses>();
        var codigo = (await repasses.OpcoesParaRegraAsync()).Procedimentos.First(o => o.Descricao == "Consulta com preventivo").Codigo;
        foreach (var (prof, valor) in new[] { (c.Profissional, 60m), (certo, 50m) })
        {
            var regra = await repasses.IncluirRegraAsync(new NovaRegraDeRepasse(prof, null, codigo, TipoDeRepasse.ValorFixo, valor, BaseDoRepasse.Recebido,
                new DateOnly(2026, 1, 1), OrigemDaRegra.Particular));
            regra.Sucesso.Should().BeTrue(regra.Mensagem);
        }

        return (c, certo);
    }

    /// <summary>Mais um atendimento pago hoje, com o caixa já aberto.</summary>
    private static async Task<Guid> OutroAtendimentoAsync(Cenario c, int hora)
    {
        c.A.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var ag = await MarcarAsync(c, Hoje, hora, 0, c.Com);
        await ChegarEPagarAsync(c, ag, 250m);
        Gestora(c);
        await AtendidoAsync(c, ag);
        return ag;
    }

    private static async Task AtendidoAsync(Cenario c, Guid ag)
    {
        var r = await c.A.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(ag);
        r.Sucesso.Should().BeTrue(r.Mensagem);
    }

    private static async Task<Guid> FecharDoDiaAsync(Cenario c, Guid profissional)
    {
        Gestora(c);
        var r = await c.A.Servico<IServicoDeRepasses>().FecharDiaAsync(new PedidoDeFechamentoDoDia(profissional, Hoje, Hoje));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor;
    }

    private static async Task<decimal> TotalVigenteAsync(Cenario c, Guid profissional) =>
        (await c.A.Banco().Set<FechamentoDeRepasse>().AsNoTracking().Where(f => f.ProfissionalId == profissional && f.EstornadoEm == null).ToListAsync()).Sum(f => f.Total);

    private static async Task<string> NomeAsync(Cenario c, Guid profissional) =>
        (await c.A.Banco().Set<CDML.Dominio.Faturamento.ProfissionalDaClinica>().AsNoTracking().SingleAsync(p => p.Id == profissional)).Nome;
}
