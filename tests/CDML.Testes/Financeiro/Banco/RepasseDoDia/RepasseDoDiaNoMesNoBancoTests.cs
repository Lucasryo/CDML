using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco.RepasseDoDia;

/// <summary>
/// O dia e o mês juntos, sem pagar duas vezes (item 18 de financeiro-repasses.md): o mês soma o que já foi fechado por dia e fecha só
/// o que falta; com tudo fechado por dia, fechar o mês é recusado e não cria conta; o fechamento mensal de antes continua igual; o
/// convênio não entra no dia e fecha no mês. Serviço real, PostgreSQL de verdade, dados inventados.
/// </summary>
public class RepasseDoDiaNoMesNoBancoTests
{
    private static readonly DateOnly Dia10 = new(2026, 11, 10);
    private static readonly DateOnly Dia11 = new(2026, 11, 11);
    private static readonly DateOnly Hoje = CenarioDoRepasseDoDia.Hoje;
    private static readonly DateOnly DepoisDoMes = new(2026, 12, 2);

    /// <summary>Uma consulta paga em 10/11 e outra em 11/11, cada dia fechado no próprio dia (R$ 140,00 cada).</summary>
    private static async Task<(FechamentoDeRepasse Do10, FechamentoDeRepasse Do11)> DoisDiasFechadosAsync(CenarioDoRepasseDoDia c)
    {
        await c.AtendidoEPagoAsync(Dia10, 9);
        var do10 = await c.FecharDiaAsync(Dia10);
        await c.AtendidoEPagoAsync(Dia11, 9);
        var do11 = await c.FecharDiaAsync(Dia11);
        return (do10, do11);
    }

    [FatoComBanco]
    public async Task Mes_depois_dos_dias_fechados_mostra_o_fechado_por_dia_e_fecha_so_o_que_faltou()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        var (do10, do11) = await DoisDiasFechadosAsync(c);
        var (faltou, _) = await c.AtendidoEPagoAsync(Hoje, 9);
        a.Relogio.Hoje = DepoisDoMes;

        var resumo = await c.Repasses.ResumirAsync(2026, 11);
        resumo.FechadoPorDia.Should().Be(280m);
        resumo.Profissionais.Single(p => p.ProfissionalId == c.Medica).Should().BeEquivalentTo(new
        {
            Valor = 140m, FechadoNoDia = 280m, Situacao = SituacaoDoRepasse.AFechar,
        }, "o mês mostra só o que falta; o fechado por dia fica à parte");
        (resumo.AFechar, resumo.ProfissionaisAFechar).Should().Be((140m, 1));
        var previa = (await c.Repasses.CalcularPreviaAsync(c.Medica, 2026, 11))!;
        previa.Producao.Should().ContainSingle().Which.AgendamentoId.Should().Be(faltou);
        (previa.Total, previa.TotalFechadoNoDia, previa.Situacao).Should().Be((140m, 280m, SituacaoDoRepasse.AFechar));
        previa.FechadosNoDia.Select(f => f.FechamentoId).Should().BeEquivalentTo([do10.Id, do11.Id]);

        var mes = await c.Repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(c.Medica, 2026, 11, DepoisDoMes));

        mes.Sucesso.Should().BeTrue(mes.Mensagem);
        var doMes = await a.Banco().Set<FechamentoDeRepasse>().SingleAsync(f => f.Id == mes.Valor);
        (doMes.Dia, doMes.Ano, doMes.Mes, doMes.Total).Should().Be(((DateOnly?)null, 2026, 11, 140m));
        doMes.Producao.Should().ContainSingle().Which.AgendamentoId.Should().Be(faltou);
        var vigentes = await a.Banco().Set<FechamentoDeRepasse>().Where(f => f.EstornadoEm == null).ToListAsync();
        vigentes.Should().HaveCount(3);
        vigentes.SelectMany(f => f.Producao).Select(i => i.ChaveDeOrigem).Should().OnlyHaveUniqueItems("nada é pago duas vezes, nem dia × mês");
        vigentes.Sum(f => f.Total).Should().Be(420m, "três consultas, R$ 140,00 cada, uma vez cada");
        (await a.Banco().Set<Titulo>().SingleAsync(t => t.Id == doMes.TituloId)).ChaveDeOrigem
            .Should().Be(ServicoDeRepasses.ChaveDoTitulo(c.Medica, 2026, 11), "a chave da conta do mês continua a de sempre");
        (await c.ContasDeRepasseAsync()).Should().Be(3);
        (await c.Repasses.CalcularPreviaAsync(c.Medica, 2026, 11))!.Situacao.Should().Be(SituacaoDoRepasse.Fechado);
    }

    [FatoComBanco]
    public async Task Mes_com_tudo_fechado_por_dia_fica_FechadoNoDia_e_fechar_o_mes_e_recusado_sem_conta_nova()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        await DoisDiasFechadosAsync(c);
        a.Relogio.Hoje = DepoisDoMes;
        var contasAntes = await c.ContasDeRepasseAsync();

        var resumo = await c.Repasses.ResumirAsync(2026, 11);
        resumo.Profissionais.Single(p => p.ProfissionalId == c.Medica).Should().BeEquivalentTo(new
        {
            Valor = 0m, FechadoNoDia = 280m, Situacao = SituacaoDoRepasse.FechadoNoDia,
        });
        (resumo.AFechar, resumo.ProfissionaisAFechar, resumo.FechadoPorDia).Should().Be((0m, 0, 280m));
        var previa = (await c.Repasses.CalcularPreviaAsync(c.Medica, 2026, 11))!;
        (previa.Situacao, previa.Total, previa.TotalFechadoNoDia).Should().Be((SituacaoDoRepasse.FechadoNoDia, 0m, 280m));
        previa.Producao.Should().BeEmpty("o que os dias levaram não entra de novo");

        var mes = await c.Repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(c.Medica, 2026, 11, DepoisDoMes));

        (mes.Sucesso, mes.Mensagem).Should().Be((false, "Não há valor de repasse a fechar neste mês: tudo já foi fechado por dia."));
        (await c.ContasDeRepasseAsync()).Should().Be(contasAntes, "nenhuma conta nova");
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync(f => f.Dia == null)).Should().Be(0, "nenhum fechamento do mês");
        var lote = await c.Repasses.PreverLoteAsync(2026, 11);
        lote.Prontos.Should().NotContain(p => p.ProfissionalId == c.Medica, "o lote do mês também não paga de novo");
    }

    [FatoComBanco]
    public async Task Fechamento_mensal_de_antes_continua_igual_o_dia_nao_o_paga_de_novo_e_o_indice_barra_dois_mensais()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        var cincoDeOutubro = new DateOnly(2026, 10, 5);
        await c.AtendidoEPagoAsync(cincoDeOutubro, 9);
        a.Relogio.Hoje = Hoje;

        // Fechado como hoje: o mês, sem dia.
        var fechado = await c.Repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(c.Medica, 2026, 10, new DateOnly(2026, 11, 25)));
        fechado.Sucesso.Should().BeTrue(fechado.Mensagem);
        var outubro = await a.Banco().Set<FechamentoDeRepasse>().SingleAsync();
        (outubro.Dia, outubro.EhDoDia, outubro.Ano, outubro.Mes, outubro.Total).Should().Be(((DateOnly?)null, false, 2026, 10, 140m));
        (await a.Banco().Set<Titulo>().SingleAsync(t => t.Id == outubro.TituloId)).ChaveDeOrigem.Should().Be(ServicoDeRepasses.ChaveDoTitulo(c.Medica, 2026, 10));

        // Aparece como antes: fechado, sem nada fechado por dia.
        var previa = (await c.Repasses.CalcularPreviaAsync(c.Medica, 2026, 10))!;
        (previa.Situacao, previa.Total, previa.TotalFechadoNoDia).Should().Be((SituacaoDoRepasse.Fechado, 140m, 0m));
        previa.Fechamento!.FechamentoId.Should().Be(outubro.Id);
        previa.FechadosNoDia.Should().BeEmpty();
        var resumo = await c.Repasses.ResumirAsync(2026, 10);
        (resumo.FechadoPorDia, resumo.Profissionais.Single(p => p.ProfissionalId == c.Medica).Situacao).Should().Be((0m, SituacaoDoRepasse.Fechado));

        // O fechamento do mês que vale continua um por profissional e mês: o banco barra o segundo, mesmo gravado direto.
        var outro = FechamentoDeRepasse.Fechar(c.Medica, 2026, 10, new CalculoDeRepasse([], [])
        {
            Producao = [new LinhaDaProducao(OrigemDaProducao.Ajuste, $"ajuste:{Guid.NewGuid():N}", null, new DateOnly(2026, 10, 31), "Ajuste", "Teste do índice", 1, 10m, null, null, null,
                "ajuste com motivo", 10m)],
        }, c.QuemRecebe, a.Relogio.Hoje, new Autor(a.Usuario.Id, a.Usuario.Nome), a.Relogio.Agora);
        outro.LigarAoTitulo(outubro.TituloId);
        var dados = a.Servico<IDadosDoFinanceiro>();
        dados.Adicionar(outro);
        var gravar = () => dados.SalvarAsync();
        (await gravar.Should().ThrowAsync<RegistroRepetidoException>()).Which.Indice.Should().Be("IX_FechamentosDeRepasse_UmPorProfissionalEMes");
        (await a.Banco().Set<FechamentoDeRepasse>().CountAsync()).Should().Be(1);

        // O dia 05/10 não paga de novo o que o mês levou.
        (await c.Repasses.ResumirDiaAsync(cincoDeOutubro)).AFechar.Should().Be(0m);
        var doDia = await c.Repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(c.Medica, cincoDeOutubro, Hoje));
        (doDia.Sucesso, doDia.Mensagem).Should().Be((false, "Não há valor de repasse a fechar neste dia."));
        (await c.ContasDeRepasseAsync()).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Medico_com_dia_fechado_e_atendimento_aberto_no_mes_corrente_segue_a_fechar()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Dia11, 9);
        await c.FecharDiaAsync(Dia11);
        await c.AtendidoEPagoAsync(Hoje, 9);

        var resumo = await c.Repasses.ResumirAsync(2026, 11);

        resumo.Profissionais.Single(p => p.ProfissionalId == c.Medica).Should().BeEquivalentTo(new
        {
            Valor = 140m, FechadoNoDia = 140m, Situacao = SituacaoDoRepasse.AFechar,
        }, "o que está aberto hoje não some atrás do dia já fechado");
        (resumo.AFechar, resumo.ProfissionaisAFechar).Should().Be((140m, 1));
    }

    [FatoComBanco]
    public async Task Conta_acima_do_limite_volta_marcada_como_aguardando_aprovacao()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        (await c.A.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(100m, null, null, null, null, null))).Sucesso.Should().BeTrue();
        await c.AtendidoEPagoAsync(Hoje, 9);
        await c.FecharDiaAsync(Hoje);

        var doDia = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!.Fechamentos.Should().ContainSingle().Subject;

        (doDia.AguardaAprovacao, doDia.Paga).Should().Be((true, false));
        var titulo = await c.A.Banco().Set<Titulo>().SingleAsync(t => t.Origem == OrigemDoTitulo.Repasse);
        doDia.Conta.Should().Be(titulo.Descricao, "o link busca a conta por este texto");
    }

    [FatoComBanco]
    public async Task Convenio_nao_entra_no_dia_e_fecha_no_mes_sem_dobrar_o_particular()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var a = c.A;
        await c.AtendidoEPagoAsync(Hoje, 9);
        var guia = await c.GuiaDoConvenioAsync();

        var previa = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!;
        previa.AFechar.Should().ContainSingle().Which.Origem.Should().Be(OrigemDaProducao.Particular, "a guia de convênio fica no mês");
        previa.Total.Should().Be(140m);
        (await c.Repasses.ResumirDiaAsync(Hoje)).Profissionais.Single(p => p.ProfissionalId == c.Medica).AFechar.Should().Be(140m);
        var doDia = await c.FecharDiaAsync(Hoje);
        doDia.Itens.Should().BeEmpty();
        doDia.Producao.Should().ContainSingle();

        a.Relogio.Hoje = DepoisDoMes;
        var mes = (await c.Repasses.CalcularPreviaAsync(c.Medica, 2026, 11))!;
        mes.Guias.Should().ContainSingle().Which.GuiaId.Should().Be(guia);
        (mes.TotalDoConvenio, mes.Total, mes.TotalFechadoNoDia).Should().Be((90m, 90m, 140m), "60% de R$ 150,00 da guia; o particular já foi no dia");
        mes.Producao.Should().BeEmpty();
        var fechado = await c.Repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(c.Medica, 2026, 11, DepoisDoMes));
        fechado.Sucesso.Should().BeTrue(fechado.Mensagem);
        var doMes = await a.Banco().Set<FechamentoDeRepasse>().SingleAsync(f => f.Id == fechado.Valor);
        (doMes.Dia, doMes.Total).Should().Be(((DateOnly?)null, 90m));
        doMes.Itens.Should().ContainSingle().Which.GuiaId.Should().Be(guia);
        doMes.Producao.Should().BeEmpty();
    }
}
