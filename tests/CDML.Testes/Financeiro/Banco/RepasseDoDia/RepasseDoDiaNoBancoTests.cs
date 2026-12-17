using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco.RepasseDoDia;

/// <summary>
/// O repasse do dia (docs/decisoes/financeiro-repasses.md, item 18) com o serviço real e um PostgreSQL de verdade: fechar o dia gera o
/// fechamento com o dia e a conta a pagar que vence no dia; fechar hoje e de novo depois leva só o que entrou depois; o vencimento
/// não pode ser antes de hoje; o estorno do fechamento do dia e o estorno de recebimento depois dele. Dados inventados.
/// </summary>
public class RepasseDoDiaNoBancoTests
{
    private static readonly DateOnly Hoje = CenarioDoRepasseDoDia.Hoje;
    private static readonly DateOnly Ontem = Hoje.AddDays(-1);

    [FatoComBanco]
    public async Task Fechar_o_dia_gera_o_fechamento_com_o_dia_e_a_conta_a_pagar_que_vence_no_dia_com_a_chave_do_dia()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        // Paga ontem, ao marcar, e atendida hoje: entra hoje (o dia do atendimento, a data de entrada), não ontem.
        await c.AtendidoAsync(Hoje, 8, pagoAoMarcar: true);
        await c.AtendidoEPagoAsync(Hoje, 9);
        var daSessao = await c.AtendidoAsync(Hoje, 10);
        await c.SessaoDePacoteAsync(daSessao);
        var titulosAntes = await c.ContasDeRepasseAsync();

        var resumo = await c.Repasses.ResumirDiaAsync(Hoje);
        (resumo.Dia, resumo.AFechar, resumo.Fechado, resumo.ProfissionaisAFechar, resumo.Impedimento).Should().Be((Hoje, 320m, 0m, 1, (string?)null));
        resumo.Profissionais.Should().ContainSingle(p => p.ProfissionalId == c.Medica).Which.Should().BeEquivalentTo(new
        {
            Nome = "Dra. Exemplo Dia", AFechar = 320m, Fechado = 0m, Atendimentos = 3, Fechamentos = 0, Situacao = SituacaoDoRepasse.AFechar,
        });
        (await c.Repasses.ResumirDiaAsync(Ontem)).Profissionais.Where(p => p.ProfissionalId == c.Medica).Sum(p => p.AFechar)
            .Should().Be(0m, "paga ontem e atendida hoje não entra ontem");

        var previa = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!;
        previa.AFechar.Select(l => (l.Origem, l.ValorBase, l.Valor)).Should().BeEquivalentTo(new[]
        {
            (OrigemDaProducao.Particular, 350m, 140m),
            (OrigemDaProducao.Particular, 350m, 140m),
            (OrigemDaProducao.SessaoDePacote, 100m, 40m),
        });
        (previa.Dia, previa.Total, previa.Situacao, previa.Impedimento).Should().Be((Hoje, 320m, SituacaoDoRepasse.AFechar, (string?)null));
        previa.Categorias.Should().BeEmpty("o plano inicial já traz a categoria de repasses");
        previa.Fechamentos.Should().BeEmpty();

        var fechado = await c.Repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(c.Medica, Hoje, Hoje));

        fechado.Sucesso.Should().BeTrue(fechado.Mensagem);
        var f = await a.Banco().Set<FechamentoDeRepasse>().SingleAsync();
        f.Id.Should().Be(fechado.Valor);
        (f.Dia, f.EhDoDia, f.Ano, f.Mes, f.ProfissionalId, f.Total, f.ContraparteId, f.FechadoPorNome, f.Vigente)
            .Should().Be(((DateOnly?)Hoje, true, 2026, 11, c.Medica, 320m, c.QuemRecebe, "Renata Gestora", true));
        f.FechadoPorId.Should().Be(a.Usuario.Id);
        f.Itens.Should().BeEmpty("guia de convênio não entra no dia");
        f.Producao.Select(i => i.ComoLinha()).Should().BeEquivalentTo(previa.AFechar,
            o => o.Excluding(l => l.OQueFoiFeito).Excluding(l => l.Natureza).Excluding(l => l.PelaRegraGeral), "o fechado é o que estava na prévia");

        (await c.ContasDeRepasseAsync()).Should().Be(titulosAntes + 1);
        var titulo = await a.Banco().Set<Titulo>().SingleAsync(t => t.Id == f.TituloId);
        (titulo.Natureza, titulo.Origem, titulo.ContraparteId, titulo.ValorTotal, titulo.Cancelado).Should().Be((NaturezaDoTitulo.Pagar, OrigemDoTitulo.Repasse, c.QuemRecebe, 320m, false));
        titulo.ChaveDeOrigem.Should().Be(CenarioDoRepasseDoDia.ChaveDoDia(c.Medica, Hoje, f.Id), "a chave combinada: profissional, dia e fechamento");
        titulo.CategoriaId.Should().Be(await a.CategoriaAsync("5.01"));
        titulo.Parcelas.Should().ContainSingle().Which.Vencimento.Should().Be(Hoje, "a conta do dia vence no próprio dia");
        titulo.Descricao.Should().Contain("Dra. Exemplo Dia");

        // Tudo auditado no mesmo salvamento, com quem fez login.
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.EntidadeId == f.Id || r.EntidadeId == titulo.Id).ToListAsync();
        trilha.Should().Contain(r => r.EntidadeId == f.Id && r.Acao.StartsWith("repasse.", StringComparison.Ordinal));
        trilha.Should().Contain(r => r.EntidadeId == titulo.Id);
        trilha.Should().OnlyContain(r => r.UsuarioId == a.Usuario.Id && r.UsuarioNome == "Renata Gestora");

        // Depois: nada a fechar, o fechamento à vista com a conta e as linhas.
        var depois = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!;
        (depois.Situacao, depois.Total, depois.Fechado).Should().Be((SituacaoDoRepasse.Fechado, 0m, 320m));
        depois.AFechar.Should().BeEmpty();
        depois.Fechamentos.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            FechamentoId = f.Id, Dia = Hoje, Total = 320m, FechadoPor = "Renata Gestora", TituloId = titulo.Id, Vencimento = (DateOnly?)Hoje,
        });
        depois.Fechamentos[0].Producao.Should().HaveCount(3);
        (await c.Repasses.ResumirDiaAsync(Hoje)).Profissionais.Single(p => p.ProfissionalId == c.Medica).Should().BeEquivalentTo(new
        {
            AFechar = 0m, Fechado = 320m, Fechamentos = 1, Situacao = SituacaoDoRepasse.Fechado,
        });
    }

    [FatoComBanco]
    public async Task Fechar_hoje_e_fechar_de_novo_depois_leva_so_o_que_entrou_depois_com_outra_conta_a_pagar()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        await c.AtendidoEPagoAsync(Hoje, 9);
        var primeiro = await c.FecharDiaAsync(Hoje);

        // Mais um paciente atendido e pago depois do fechamento: aparece "a fechar", só ele.
        var (depois, _) = await c.AtendidoEPagoAsync(Hoje, 11);
        var noDia = (await c.Repasses.ResumirDiaAsync(Hoje)).Profissionais.Single(p => p.ProfissionalId == c.Medica);
        (noDia.AFechar, noDia.Fechado, noDia.Fechamentos, noDia.Situacao).Should().Be((140m, 140m, 1, SituacaoDoRepasse.AFechar));
        var previa = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!;
        previa.AFechar.Should().ContainSingle().Which.AgendamentoId.Should().Be(depois);
        (previa.Total, previa.Fechado).Should().Be((140m, 140m));

        a.Relogio.Hora = new TimeOnly(11, 30); // o segundo fechamento é mais tarde no mesmo dia
        var segundo = await c.FecharDiaAsync(Hoje);

        (segundo.Dia, segundo.Total).Should().Be(((DateOnly?)Hoje, 140m));
        segundo.Producao.Should().ContainSingle().Which.AgendamentoId.Should().Be(depois);
        var fechamentos = await a.Banco().Set<FechamentoDeRepasse>().Where(f => f.EstornadoEm == null).ToListAsync();
        fechamentos.Should().HaveCount(2, "pode haver mais de um fechamento do mesmo dia").And.OnlyContain(f => f.Dia == Hoje && f.ProfissionalId == c.Medica);
        var chaves = fechamentos.SelectMany(f => f.Producao).Select(i => i.ChaveDeOrigem).ToList();
        chaves.Should().OnlyHaveUniqueItems("o mesmo atendimento não entra em dois fechamentos do dia");
        var contas = await a.Banco().Set<Titulo>().Where(t => t.Origem == OrigemDoTitulo.Repasse).ToListAsync();
        contas.Should().HaveCount(2);
        contas.Select(t => t.ChaveDeOrigem).Should().BeEquivalentTo(
            [CenarioDoRepasseDoDia.ChaveDoDia(c.Medica, Hoje, primeiro.Id), CenarioDoRepasseDoDia.ChaveDoDia(c.Medica, Hoje, segundo.Id)]);
        contas.Select(t => t.ValorTotal).Should().Equal(140m, 140m);

        var fim = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!;
        (fim.Situacao, fim.Total, fim.Fechado).Should().Be((SituacaoDoRepasse.Fechado, 0m, 280m));
        fim.Fechamentos.Select(x => x.FechamentoId).Should().Equal([segundo.Id, primeiro.Id], "do mais recente ao mais antigo");
    }

    [FatoComBanco]
    public async Task Dia_que_ja_passou_fecha_com_vencimento_de_hoje_e_o_vencimento_nao_pode_faltar_nem_ser_antes_de_hoje()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        await c.AtendidoEPagoAsync(Ontem, 9);
        a.Relogio.Hoje = Hoje;

        var semVencimento = await c.Repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(c.Medica, Ontem, null));
        (semVencimento.Sucesso, semVencimento.Campo, semVencimento.Mensagem).Should().Be((false, "vencimento", "Informe o vencimento da conta a pagar."));
        var antes = await c.Repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(c.Medica, Ontem, Ontem));
        (antes.Sucesso, antes.Campo, antes.Mensagem).Should().Be((false, "vencimento", "O vencimento da conta a pagar não pode ser antes de hoje."));
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(0, "recusa não grava nada");
        (await c.ContasDeRepasseAsync()).Should().Be(0);

        var f = await c.FecharDiaAsync(Ontem);

        (f.Dia, f.Total).Should().Be(((DateOnly?)Ontem, 140m));
        var titulo = await a.Banco().Set<Titulo>().SingleAsync(t => t.Id == f.TituloId);
        titulo.Parcelas.Single().Vencimento.Should().Be(Hoje);
        titulo.ChaveDeOrigem.Should().Be(CenarioDoRepasseDoDia.ChaveDoDia(c.Medica, Ontem, f.Id), "a chave leva o dia fechado, não o dia de hoje");
    }

    [FatoComBanco]
    public async Task Estornar_o_fechamento_do_dia_guarda_a_trilha_cancela_a_conta_e_devolve_as_linhas_para_fechar_de_novo()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        await c.AtendidoEPagoAsync(Hoje, 9);
        var f = await c.FecharDiaAsync(Hoje);
        a.Usuario.Entrar("Helena Diretora", CenarioDoRepasseDoDia.PermissoesDoGestor);

        var estorno = await c.Repasses.EstornarFechamentoAsync(f.Id, " Fechei com o paciente errado ");

        estorno.Sucesso.Should().BeTrue(estorno.Mensagem);
        var estornado = await a.Banco().Set<FechamentoDeRepasse>().SingleAsync();
        (estornado.Vigente, estornado.EstornadoPorNome, estornado.EstornadoPorId, estornado.MotivoDoEstorno, estornado.Total, estornado.Dia)
            .Should().Be((false, "Helena Diretora", a.Usuario.Id, "Fechei com o paciente errado", 140m, (DateOnly?)Hoje));
        estornado.EstornadoEm.Should().NotBeNull();
        estornado.Producao.Should().ContainSingle("nada se apaga").Which.EstornadoEm.Should().NotBeNull();
        var conta = await a.Banco().Set<Titulo>().SingleAsync(t => t.Id == f.TituloId);
        (conta.Cancelado, conta.CanceladoPorNome).Should().Be((true, "Helena Diretora"));
        conta.ChaveDeOrigem.Should().Be(CenarioDoRepasseDoDia.ChaveDoDia(c.Medica, Hoje, f.Id), "a chave do dia leva o id do fechamento: não se repete e não precisa ser liberada");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.EntidadeId == f.Id && r.Acao == "repasse.estornado" && r.UsuarioNome == "Helena Diretora"
            && r.Motivo == "Fechei com o paciente errado")).Should().Be(1);

        // As linhas voltam para "a fechar", com o estornado à vista.
        var previa = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!;
        (previa.Situacao, previa.Total).Should().Be((SituacaoDoRepasse.AFechar, 140m));
        previa.Fechamentos.Should().BeEmpty();
        previa.Estornados.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            FechamentoId = f.Id, Total = 140m, FechadoPor = "Renata Gestora", EstornadoPor = "Helena Diretora", Motivo = "Fechei com o paciente errado",
        });
        var deNovoNaoEstorna = await c.Repasses.EstornarFechamentoAsync(f.Id, "Outra vez");
        (deNovoNaoEstorna.Sucesso, deNovoNaoEstorna.Mensagem).Should().Be((false, "Este dia já foi reaberto por Helena Diretora em 12/11/2026."));

        // Fechar de novo funciona: fechamento novo, conta nova, o estornado guardado.
        var novo = await c.FecharDiaAsync(Hoje);
        novo.Id.Should().NotBe(f.Id);
        novo.Total.Should().Be(140m);
        var contas = await a.Banco().Set<Titulo>().Where(t => t.Origem == OrigemDoTitulo.Repasse).ToListAsync();
        contas.Should().HaveCount(2);
        contas.Single(t => !t.Cancelado).ChaveDeOrigem.Should().Be(CenarioDoRepasseDoDia.ChaveDoDia(c.Medica, Hoje, novo.Id));
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(2);
    }

    [FatoComBanco]
    public async Task Estorno_de_recebimento_depois_do_fechamento_do_dia_abate_no_proximo_fechamento_uma_vez_so()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        var (_, recebimento) = await c.AtendidoEPagoAsync(Hoje, 9);
        var doDia12 = await c.FecharDiaAsync(Hoje);

        // No dia seguinte o recebimento é estornado no balcão; dois pacientes novos entram.
        var amanha = Hoje.AddDays(1);
        a.Relogio.Hoje = amanha;
        (await a.Servico<IServicoDoBalcao>().EstornarAsync(recebimento, "Paciente desistiu do atendimento")).Sucesso.Should().BeTrue();
        await c.AtendidoEPagoAsync(amanha, 9);
        await c.AtendidoEPagoAsync(amanha, 10);

        var previa = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, amanha))!;
        previa.AFechar.Select(l => (l.Origem, l.Valor)).Should().BeEquivalentTo(new[]
        {
            (OrigemDaProducao.Particular, 140m),
            (OrigemDaProducao.Particular, 140m),
            (OrigemDaProducao.EstornoDoParticular, -140m),
        });
        previa.Total.Should().Be(140m);
        previa.AFechar.Single(l => l.Origem == OrigemDaProducao.EstornoDoParticular).ChaveDeOrigem
            .Should().Be("abate:" + doDia12.Producao.Single().ChaveDeOrigem);

        var f = await c.FecharDiaAsync(amanha);

        f.Total.Should().Be(140m);
        f.Producao.Should().Contain(i => i.Origem == OrigemDaProducao.EstornoDoParticular && i.Valor == -140m);
        (await a.Banco().Set<FechamentoDeRepasse>().SingleAsync(x => x.Id == doDia12.Id)).Vigente.Should().BeTrue("o fechamento de ontem não muda: o abatimento vai no próximo");
        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, amanha))!.AFechar.Should().BeEmpty("o abatimento entra uma vez só");

        // Num dia seguinte com valor, o abatimento já levado não volta.
        var terca = new DateOnly(2026, 11, 17);
        await c.AtendidoEPagoAsync(terca, 9);
        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, terca))!.AFechar.Select(l => l.Origem).Should().Equal(OrigemDaProducao.Particular);
    }
}
