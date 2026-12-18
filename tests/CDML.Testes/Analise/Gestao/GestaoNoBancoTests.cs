using CDML.Aplicacao.Analise.Gestao;
using CDML.Aplicacao.Analise.Radar;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Financeiro.Banco;
using CDML.Testes.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Analise.Gestao;

/// <summary>
/// v122, regra 13 do CLAUDE.md: a Gestão lê a mesma leitura da tela de origem, e os números batem com ela, num PostgreSQL de
/// verdade. O cenário é o do RDO por profissional (hoje: quinta, 12/11/2026; Dra. Um R$ 200 na segunda e R$ 150 hoje, Dr. Dois
/// R$ 200 hoje, pacote R$ 900, conta R$ 120 e saída R$ 30): Produção = relatório de Produção, Ocupação e faltas = RDO, Ranking =
/// faturado do RDO, Resultado = Fluxo de caixa, Projeção de 30 dias = "O mês que vem aí".
/// </summary>
public class GestaoNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Primeiro = new(2026, 11, 1);
    private static readonly DateOnly Ultimo = new(2026, 11, 30);

    private static decimal Numero(RelatorioPronto r, string rotulo) =>
        Convert.ToDecimal(r.Numeros.Single(n => n.Rotulo == rotulo).Valor, System.Globalization.CultureInfo.InvariantCulture);

    [FatoComBanco]
    public async Task Producao_ocupacao_e_ranking_batem_com_o_relatorio_de_producao_e_com_o_rdo()
    {
        var (a, um, dois, _) = await RdoPorProfissionalNoBancoTests.CenarioAsync();
        await using var _a = a;
        var central = a.Servico<ICentralDeRelatorios>();
        var gestao = a.Servico<IProducaoEAgenda>();

        foreach (var (de, ate, prof) in new[] { (Hoje, Hoje, (Guid?)null), (Primeiro, Ultimo, null), (Primeiro, Ultimo, um), (Hoje, Hoje, dois) })
        {
            var filtro = new FiltroDaGestao(de, ate, prof);
            var producao = await gestao.ProducaoAsync(filtro);
            var relatorio = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Producao, de, ate, prof));
            producao.Atendimentos.Should().Be((int)Numero(relatorio, "Atendimentos"), $"{de}–{ate}");
            producao.Faturado.Should().Be(Numero(relatorio, "Produzido"));
            producao.Recebido.Should().Be(Numero(relatorio, "Recebido dos atendimentos"));

            var rdo = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, de, ate, prof));
            var agenda = await gestao.AgendaAsync(filtro);
            agenda.Total.Agendados.Should().Be((int)Numero(rdo, "Agendados"));
            agenda.Total.Faltas.Should().Be((int)Numero(rdo, "Faltas"));
            agenda.Total.Cancelados.Should().Be((int)Numero(rdo, "Cancelamentos"));
            var ocupacao = rdo.Numeros.Single(n => n.Rotulo == "Ocupação").Valor;
            agenda.Total.Ocupacao.Should().Be(ocupacao is null ? null : Convert.ToDecimal(ocupacao, System.Globalization.CultureInfo.InvariantCulture));
            agenda.PorProfissional.Sum(p => p.Agendados).Should().Be(agenda.Total.Agendados, "a soma das linhas fecha com o total");
            agenda.PorDiaDaSemana.Sum(p => p.Agendados).Should().Be(agenda.Total.Agendados);

            var ranking = await gestao.RankingAsync(filtro);
            ranking.Valor.Should().Be(Numero(rdo, "Faturado"));
        }

        var hoje = await gestao.ProducaoAsync(new FiltroDaGestao(Hoje, Hoje));
        hoje.Profissionais.Select(p => (p.Nome, p.Atendimentos, p.Recebido)).Should().BeEquivalentTo([("Dra. Fictícia Um", 1, 150m), ("Dr. Fictício Dois", 1, 200m)]);
        hoje.SemRepasse.Should().BeNull("o dia tem repasse");
        hoje.FicaNaClinica.Should().Be(hoje.Recebido - hoje.Repasse);
        var esteMes = await gestao.ProducaoAsync(new FiltroDaGestao(Primeiro, Hoje));
        var mesInteiro = await gestao.ProducaoAsync(new FiltroDaGestao(Primeiro, Ultimo));
        (esteMes.SemRepasse, esteMes.ApoioDoRepasse).Should().Be(((string?)null, RegrasDaGestao.FrasePreviaDoRepasse), "\"Este mês\" mostra a competência, prévia até o fechamento");
        esteMes.Repasse.Should().Be(mesInteiro.Repasse, "o mesmo número de Repasses › Mês");
        var resumoDoMes = await a.Servico<IServicoDeRepasses>().ResumirAsync(Primeiro.Year, Primeiro.Month);
        esteMes.Repasse.Should().Be(resumoDoMes.Profissionais.Sum(x => x.Valor + x.FechadoNoDia));
        var quinzena = await gestao.ProducaoAsync(new FiltroDaGestao(Primeiro, new DateOnly(2026, 11, 10)));
        (quinzena.SemRepasse, quinzena.Repasse, quinzena.FicaNaClinica).Should().Be((RegrasDaGestao.FraseSemRepasse, (decimal?)null, (decimal?)null));

        var mes = await gestao.RankingAsync(new FiltroDaGestao(Primeiro, Ultimo));
        mes.Itens.Should().ContainSingle().Which.Should().Be(new ItemDoRanking("Consulta", 3, 600m, 200m, 0), "três consultas de R$ 200");
        var agendaDoMes = await gestao.AgendaAsync(new FiltroDaGestao(Primeiro, Ultimo));
        agendaDoMes.PorDiaDaSemana.Select(d => (d.Nome, d.Atendidos)).Should().Contain([("Segunda", 1), ("Quinta", 2)]);
    }

    [FatoComBanco]
    public async Task Resultado_bate_com_o_fluxo_de_caixa_e_a_projecao_de_30_dias_com_o_mes_que_vem_ai()
    {
        var (a, um, _, _) = await RdoPorProfissionalNoBancoTests.CenarioAsync();
        await using var _a = a;
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Fictícia da Projeção", null, new DateOnly(1990, 1, 2),
            RecepcaoNoBancoTests.Cpf("418273650"), SexoDoPaciente.Feminino, "(11) 90000-0299", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, um, Hoje.AddDays(5), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null)))
            .Sucesso.Should().BeTrue();

        var gestao = a.Servico<IResultadoEProjecao>();
        foreach (var (de, ate) in new[] { (Hoje, Hoje), (Primeiro, Ultimo) })
        {
            var r = await gestao.ResultadoAsync(de, ate);
            var fluxo = await a.Servico<IRelatoriosDoFinanceiro>().FluxoDeCaixaAsync(de, ate, AgrupamentoDoFluxo.Dia);
            r.Atual.Recebido.Should().Be(fluxo.Entraram, $"{de}–{ate}: o Recebido é o Entrou do fluxo");
            r.Atual.Saiu.Should().Be(fluxo.Sairam, "o que saiu é o Saiu do fluxo");
            r.Atual.Sobra.Should().Be(fluxo.Entraram - fluxo.Sairam);
            r.Atual.RecebidoPorCategoria.Sum(p => p.Valor).Should().Be(r.Atual.Recebido, "as partes fecham com o total");
            r.Atual.ContasPorCategoria.Sum(p => p.Valor).Should().Be(r.Atual.ContasPagas);
        }

        var dia = await gestao.ResultadoAsync(Hoje, Hoje);
        dia.Atual.Recebido.Should().Be(1370m);
        (dia.Anterior.Inicio, dia.Anterior.Fim).Should().Be((Hoje.AddDays(-1), Hoje.AddDays(-1)));
        (await gestao.ResultadoAsync(Primeiro, Ultimo)).Anterior.Inicio.Should().Be(new DateOnly(2026, 10, 1));

        var p = await gestao.ProjecaoAsync(30);
        var m = await a.Servico<IMesQueVemAi>().DosProximosDiasAsync();
        p.SaldoHoje.Should().Be(m.Fatos.SaldoHoje);
        p.DosHorarios.Should().Be(m.Fatos.AReceberDoParticular).And.Be(200m, "a consulta marcada daqui a 5 dias");
        p.ContasAReceber.Should().Be(m.Fatos.ContasAReceber);
        p.ContasAPagar.Should().Be(m.Saidas);
        p.PorDia.Should().HaveCount(31, "de hoje (as contas que vencem hoje) até daqui a 30 dias").And.OnlyContain(d => d.Dia >= Hoje && d.Dia <= Hoje.AddDays(30));
        p.SaldoNoFim.Should().Be(p.SaldoHoje + p.DosHorarios + p.ContasAReceber - p.ContasAPagar);
        p.PorDia.Single(d => d.Dia == Hoje.AddDays(5)).Horarios.Should().Be(1);
        (await gestao.ProjecaoAsync(90)).PorDia.Should().HaveCount(91);
    }

    [FatoComBanco]
    public async Task A_recepcao_nao_le_a_gestao()
    {
        var (a, _, _, _) = await RdoPorProfissionalNoBancoTests.CenarioAsync();
        await using var _a = a;
        a.Usuario.Entrar("Joana Recepção", BalcaoNoBancoTests.DaRecepcao, Guid.NewGuid());
        var filtro = new FiltroDaGestao(Hoje, Hoje);
        foreach (var ler in new Func<Task>[]
        {
            () => a.Servico<IResultadoEProjecao>().ResultadoAsync(Hoje, Hoje), () => a.Servico<IResultadoEProjecao>().ProjecaoAsync(30),
            () => a.Servico<IProducaoEAgenda>().ProducaoAsync(filtro), () => a.Servico<IProducaoEAgenda>().AgendaAsync(filtro),
            () => a.Servico<IProducaoEAgenda>().RankingAsync(filtro),
        })
        {
            await ler.Should().ThrowAsync<UnauthorizedAccessException>();
        }

        // Só o financeiro, sem a permissão da gestão, também não lê.
        a.Usuario.Entrar("Fábio Financeiro", [PermissoesDoFinanceiro.Ver], Guid.NewGuid());
        var soFinanceiro = () => a.Servico<IProducaoEAgenda>().RankingAsync(filtro);
        await soFinanceiro.Should().ThrowAsync<UnauthorizedAccessException>();
    }
}
