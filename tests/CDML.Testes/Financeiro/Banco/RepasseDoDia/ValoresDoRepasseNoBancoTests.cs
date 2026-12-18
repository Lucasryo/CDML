using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco.RepasseDoDia;

/// <summary>
/// v121 (dono, 17/12/2026): mudar a célula da tabela dos valores do repasse encerra a regra de ontem e cria a de hoje no mesmo
/// salvamento, com a trilha; o dia já fechado não muda e o atendimento de hoje paga o valor novo. Serviço real, PostgreSQL de
/// verdade, dados inventados (consulta de R$ 350,00; a médica tinha 40%).
/// </summary>
public class ValoresDoRepasseNoBancoTests
{
    private static readonly DateOnly Dia10 = new(2026, 11, 10);
    private static readonly DateOnly Hoje = CenarioDoRepasseDoDia.Hoje;

    [FatoComBanco]
    public async Task Mudar_a_celula_vale_de_hoje_e_o_dia_fechado_fica_como_estava()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Dia10, 9);
        await c.FecharDiaAsync(Dia10);
        c.A.Relogio.Hoje = Hoje;

        var r = await c.Repasses.DefinirValorAsync(new PedidoDeValorDoRepasse(c.Medica, LinhaDoRepasse.Geral, null, "50%"));
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var regras = await c.A.Banco().Set<RegraDeRepasse>().AsNoTracking().Where(x => x.ProfissionalId == c.Medica).OrderBy(x => x.VigenteDe).ToListAsync();
        regras.Should().HaveCount(2);
        (regras[0].Id, regras[0].VigenteAte).Should().Be((c.Regra, Hoje.AddDays(-1)));
        (regras[1].VigenteDe, regras[1].VigenteAte, regras[1].Valor).Should().Be((Hoje, (DateOnly?)null, 50m));
        var trilha = await c.A.Banco().Set<RegistroDeAuditoria>().Where(x => x.Entidade == nameof(RegraDeRepasse) && x.Acao.StartsWith("repasse.regra."))
            .Select(x => x.Acao).ToListAsync();
        trilha.Should().Contain(["repasse.regra.encerrada", "repasse.regra.incluida"]);

        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Dia10))!.ComoDemonstrativo().TotalFechadoNoDia.Should().Be(140m, "o dia 10 fechou com 40%");
        await c.AtendidoEPagoAsync(Hoje, 9);
        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!.Total.Should().Be(175m, "hoje vale 50% de R$ 350,00");

        var tabela = await c.Repasses.LerTabelaAsync(c.Medica);
        tabela.Linhas[0].Celula(null)!.Should().Match<CelulaDoRepasse>(x => x.Propria && x.Valor == "50%");
    }

    /// <summary>
    /// v122 (A22): o "Vale desde" num dia passado refaz o dia ainda aberto pelo valor novo, com a data na trilha; a data futura volta
    /// no campo da data e nada muda.
    /// </summary>
    [FatoComBanco]
    public async Task Vale_desde_um_dia_aberto_paga_o_valor_novo_e_a_data_futura_e_recusada()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Dia10, 9);
        c.A.Relogio.Hoje = Hoje;
        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Dia10))!.Total.Should().Be(140m, "antes, 40% de R$ 350,00");

        var futura = await c.Repasses.DefinirValorAsync(new PedidoDeValorDoRepasse(c.Medica, LinhaDoRepasse.Geral, null, "50%", Hoje.AddDays(1)));
        futura.Sucesso.Should().BeFalse();
        futura.Campo.Should().Be("valeDesde");
        (await c.A.Banco().Set<RegraDeRepasse>().AsNoTracking().CountAsync(x => x.ProfissionalId == c.Medica)).Should().Be(1);

        var r = await c.Repasses.DefinirValorAsync(new PedidoDeValorDoRepasse(c.Medica, LinhaDoRepasse.Geral, null, "50%", Dia10));
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var regras = await c.A.Banco().Set<RegraDeRepasse>().AsNoTracking().Where(x => x.ProfissionalId == c.Medica).OrderBy(x => x.VigenteDe).ToListAsync();
        (regras[0].Id, regras[0].VigenteAte).Should().Be((c.Regra, Dia10.AddDays(-1)));
        (regras[1].VigenteDe, regras[1].Valor).Should().Be((Dia10, 50m));
        (await c.A.Banco().Set<RegistroDeAuditoria>().Where(x => x.Acao == "repasse.regra.incluida").Select(x => x.Resumo).ToListAsync())
            .Should().ContainSingle(x => x.EndsWith("a partir de 10/11/2026", StringComparison.Ordinal));
        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Dia10))!.Total.Should().Be(175m, "o dia 10 ainda aberto passa a 50%");
    }

    [FatoComBanco]
    public async Task Sem_a_permissao_recusa_e_nada_muda()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var trilhaAntes = await c.A.Banco().Set<RegistroDeAuditoria>().CountAsync();
        c.A.Usuario.Entrar("Pessoa Só Lê", [PermissoesDoFinanceiro.Ver]);

        var r = await c.Repasses.DefinirValorAsync(new PedidoDeValorDoRepasse(c.Medica, LinhaDoRepasse.Geral, null, "50%"));

        r.Sucesso.Should().BeFalse();
        (await c.Repasses.LerTabelaAsync(c.Medica)).Pode.Should().BeFalse();
        (await c.A.Banco().Set<RegistroDeAuditoria>().CountAsync()).Should().Be(trilhaAntes);
        (await c.A.Banco().Set<RegraDeRepasse>().AsNoTracking().SingleAsync(x => x.Id == c.Regra)).VigenteAte.Should().BeNull();

        // Prova negativa: a gestora, com a mesma célula, muda.
        c.VoltarAGestora();
        (await c.Repasses.DefinirValorAsync(new PedidoDeValorDoRepasse(c.Medica, LinhaDoRepasse.Geral, null, "50%"))).Sucesso.Should().BeTrue();
    }
}
