using CDML.Dominio.Acesso;
using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Analise.Metas;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Analise;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// v111, "Metas da clínica" num PostgreSQL de verdade: os números da visão são os do RDO (o mesmo dia fictício do
/// <see cref="RdoNoBancoTests"/>: quinta, 12/11/2026, mais o Retorno de ontem e uma Consulta em 20/10), a meta vale até mudar,
/// só a gerência define e o recurso desligado fecha a visão. No mês até o dia: agendados 5, faltas 1 (20%), realizados 4,
/// faturado 690, ticket 690 ÷ 4 = 172,50, recebido 400. Em outubro inteiro: 1 realizado de R$ 200, no dia 20, nada recebido.
/// </summary>
public class MetasDaClinicaNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Ontem = Hoje.AddDays(-1);
    private static readonly DateOnly Mes = new(2026, 11, 1);

    private static async Task<(AmbienteComBanco A, Guid Profissional)> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco fictício · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Fictícia das Metas", "CRM", "654378", "SP", "225125", "Clínica geral"))).Valor;
        Gestora(a);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 200m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Retorno, null, null, "Retorno", 90m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await tabela.DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(10, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        await HorarioDaClinicaDeTeste.DefinirAsync(a, HorarioDaClinicaDeTeste.SegASex, 8, 10);

        var pacientes = new List<Guid>();
        for (var i = 0; i < 7; i++)
        {
            pacientes.Add((await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente($"Paciente Fictícia das Metas {i}", null, new DateOnly(1980 + i, 3, 14),
                RecepcaoNoBancoTests.Cpf($"51823760{i}"), SexoDoPaciente.Feminino, $"(11) 90000-02{i:D2}", null, null, null, false, false, false, null, null, null, null, null, null))).Valor);
        }

        var agenda = a.Servico<IServicoDaAgenda>();
        var atendimento = a.Servico<IServicoDoAtendimento>();
        async Task<Guid> MarcarAsync(Guid paciente, DateOnly dia, int h, int m, TipoDeAgendamento tipo = TipoDeAgendamento.Consulta, bool encaixe = false)
        {
            var r = await agenda.MarcarAsync(new DadosDoAgendamento(paciente, prof, dia, new TimeOnly(h, m), tipo, null, encaixe));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor!.AgendamentoId;
        }

        async Task AtenderAsync(Guid ag)
        {
            (await atendimento.RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0200", null, null))).Sucesso.Should().BeTrue();
            (await atendimento.MarcarAtendidoAsync(ag)).Sucesso.Should().BeTrue();
        }

        // Outubro (o "mês passado", inteiro): uma Consulta atendida na terça, 20/10, sem pagar. Fica DEPOIS do dia 12 de propósito
        // (R2-5): só até o mesmo dia de hoje, o mês passado sairia zerado enquanto o Resultado mostra o mês inteiro.
        var outubro = new DateOnly(2026, 10, 20);
        a.Relogio.Hoje = outubro.AddDays(-2);
        var deOutubro = await MarcarAsync(pacientes[6], outubro, 8, 0);
        a.Relogio.Hoje = outubro;
        await AtenderAsync(deOutubro);

        a.Relogio.Hoje = Ontem.AddDays(-1);
        var retornoDeOntem = await MarcarAsync(pacientes[5], Ontem, 8, 0, TipoDeAgendamento.Retorno);
        var p0800 = await MarcarAsync(pacientes[0], Hoje, 8, 0);
        var p0830 = await MarcarAsync(pacientes[1], Hoje, 8, 30);
        var p0900 = await MarcarAsync(pacientes[2], Hoje, 9, 0);
        var p0930 = await MarcarAsync(pacientes[3], Hoje, 9, 30);
        var encaixe = await MarcarAsync(pacientes[4], Hoje, 8, 0, encaixe: true);
        a.Relogio.Hoje = Ontem;
        await AtenderAsync(retornoDeOntem);

        a.Relogio.Hoje = Hoje;
        var balcao = a.Servico<IServicoDoBalcao>();
        PagamentoNoBalcao Pagamento(Guid ag, FormaNoBalcao forma, decimal valor) => new(ag, null, 0m, null, [new ParteInformada(forma, valor)], PixConferido: true, Guid.NewGuid());
        await AtenderAsync(p0800);
        (await balcao.ReceberAsync(Pagamento(p0800, FormaNoBalcao.Pix, 200m))).Sucesso.Should().BeTrue();
        await AtenderAsync(p0830);
        await AtenderAsync(encaixe);
        (await balcao.ReceberAsync(Pagamento(encaixe, FormaNoBalcao.Dinheiro, 200m))).Sucesso.Should().BeTrue();
        (await atendimento.RegistrarFaltaAsync(p0900)).Sucesso.Should().BeTrue();
        (await agenda.CancelarAsync(p0930, "Paciente fictícia desmarcou")).Sucesso.Should().BeTrue();
        return (a, prof);
    }

    private static void Gestora(AmbienteComBanco a) =>
        a.Usuario.Entrar("Renata Gestora Fictícia", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDaAnalise.DefinirMeta,
            PermissoesDoAcesso.ConfigurarRecursos, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao]);

    [FatoComBanco]
    public async Task Os_numeros_da_visao_sao_os_do_rdo_no_mes_no_mes_passado_e_por_profissional()
    {
        var (a, prof) = await CenarioAsync();
        await using var _ = a;
        var central = a.Servico<ICentralDeRelatorios>();
        var metas = a.Servico<IMetasDaClinica>();

        var rdo = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Mes, Hoje));
        var painel = await metas.PainelAsync();
        (painel.Mes, painel.Ate, painel.Alvo, painel.ProfissionalId).Should().Be((Mes, Hoje, "A clínica", (Guid?)null));

        // Batem com o RDO pedido na tela (Relatórios › RDO, de 01/11 a 12/11) e com a conta feita à mão.
        Atual(painel, IndicadorDaMeta.Ocupacao).Should().Be(NumerosDoRdo.Numero(rdo, "Ocupação")).And.NotBeNull();
        Atual(painel, IndicadorDaMeta.Faltas).Should().Be(NumerosDoRdo.DaTabela(rdo, "Movimento", "% falta")).And.Be(20m, "1 falta ÷ 5 agendados no mês até o dia");
        Atual(painel, IndicadorDaMeta.Ticket).Should().Be(NumerosDoRdo.Numero(rdo, "Ticket médio")).And.Be(172.50m, "690 ÷ 4 realizados com valor");
        Atual(painel, IndicadorDaMeta.Receita).Should().Be(NumerosDoRdo.Numero(rdo, "Recebido")).And.Be(400m, "na clínica, a receita é o Recebido do RDO");
        var ofertados = (int)NumerosDoRdo.DaTabela(rdo, "Frequência e ocupação", "Horários ofertados")!.Value;
        Linha(painel, IndicadorDaMeta.Ocupacao).Apoio.Should().Be($"5 de {ofertados} horários");
        Linha(painel, IndicadorDaMeta.Faltas).Apoio.Should().Be("1 de 5 agendados");

        // O mês passado inteiro (01/10 a 31/10) é o RDO desse intervalo.
        var outubro = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));
        Linha(painel, IndicadorDaMeta.Ticket).MesPassado.Should().Be(NumerosDoRdo.Numero(outubro, "Ticket médio")).And.Be(200m);
        Linha(painel, IndicadorDaMeta.Ocupacao).MesPassado.Should().Be(NumerosDoRdo.Numero(outubro, "Ocupação")).And.NotBeNull();
        Linha(painel, IndicadorDaMeta.Receita).MesPassado.Should().Be(0m, "a Consulta de outubro não foi paga");
        Linha(painel, IndicadorDaMeta.Ticket).MediaDosTresMeses.Should().Be(200m, "setembro e agosto não têm atendimento: a média é só de outubro");
        (Linha(painel, IndicadorDaMeta.Receita).MediaDosTresMeses, Linha(painel, IndicadorDaMeta.Receita).ApoioDaMedia).Should().Be(((decimal?)0m, "média de 1 mês com dado"));

        // O ritmo usa a oferta do mês inteiro, que é a do RDO do último dia do mês (o acumulado dele).
        var fim = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 30)));
        var doMes = (int)NumerosDoRdo.DaTabela(fim, "Frequência e ocupação", "Horários ofertados")!.Value;
        doMes.Should().BeGreaterThan(ofertados);
        var projecao = Math.Round(400m * doMes / ofertados, 2, MidpointRounding.AwayFromZero);
        painel.Ritmo.Should().NotBeNull().And.Contain("No ritmo atual, a receita fecha o mês em").And.Contain(projecao.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")));

        // Por profissional: o RDO com o filtro dele; a receita é o Faturado (o que ele produziu).
        var doProfissional = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Mes, Hoje, prof));
        var dele = await metas.PainelAsync(prof);
        dele.Alvo.Should().Be("Dra. Fictícia das Metas");
        Atual(dele, IndicadorDaMeta.Receita).Should().Be(NumerosDoRdo.Numero(doProfissional, "Faturado")).And.Be(690m);
        Linha(dele, IndicadorDaMeta.Receita).Rotulo.Should().Be("Receita (produzido)");
        Atual(dele, IndicadorDaMeta.Ocupacao).Should().Be(NumerosDoRdo.Numero(doProfissional, "Ocupação"));
        painel.Profissionais.Should().ContainSingle().Which.Should().Be(new AlvoDaMeta(prof, "Dra. Fictícia das Metas", false));
    }

    [FatoComBanco]
    public async Task As_medias_de_3_meses_sao_so_dos_meses_com_dado_e_o_mes_vazio_no_meio_nao_entra()
    {
        // v123, R3-12: agosto e outubro têm uma Consulta atendida de R$ 200, sem pagar (a conta do balcão começa em setembro);
        // setembro, no meio, só tem a grade (nada marcado).
        var (a, prof) = await CenarioAsync();
        await using var _ = a;
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Fictícia de Agosto", null, new DateOnly(1979, 3, 14),
            RecepcaoNoBancoTests.Cpf("518237619"), SexoDoPaciente.Feminino, "(11) 90000-0299", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        var agosto = new DateOnly(2026, 8, 20);
        a.Relogio.Hoje = agosto.AddDays(-2);
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, agosto, new TimeOnly(8, 0), TipoDeAgendamento.Consulta, null, false));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        var ag = marcado.Valor!.AgendamentoId;
        a.Relogio.Hoje = agosto;
        var atendimento = a.Servico<IServicoDoAtendimento>();
        (await atendimento.RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0299", null, null))).Sucesso.Should().BeTrue();
        (await atendimento.MarcarAtendidoAsync(ag)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = Hoje;

        var central = a.Servico<ICentralDeRelatorios>();
        async Task<NumerosDoRdo> MesAsync(int mes) =>
            NumerosDoRdo.Do(await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, new DateOnly(2026, mes, 1), new DateOnly(2026, mes, 1).AddMonths(1).AddDays(-1))), true);
        var (ago, set, outu) = (await MesAsync(8), await MesAsync(9), await MesAsync(10));
        (ago.Agendados, outu.Agendados).Should().Be((1, 1));

        // Prova negativa: setembro tem grade, então o RDO dá ocupação 0% e recebido zero; pela regra antiga ele entrava e puxava a média.
        (set.Ocupacao, set.Receita, set.Agendados, set.TemDado).Should().Be(((decimal?)0m, (decimal?)0m, 0, false));
        (ago.TemDado, outu.TemDado).Should().Be((true, true));

        var painel = await a.Servico<IMetasDaClinica>().PainelAsync();
        var receita = Linha(painel, IndicadorDaMeta.Receita);
        (receita.MediaDosTresMeses, receita.MesesNaMedia, receita.ApoioDaMedia).Should().Be(((decimal?)0m, 2, "média de 2 meses com dado"), "nada foi pago em agosto nem em outubro");
        var ocupacao = Linha(painel, IndicadorDaMeta.Ocupacao);
        ocupacao.MediaDosTresMeses.Should().Be(Math.Round((outu.Ocupacao!.Value + ago.Ocupacao!.Value) / 2m, 2, MidpointRounding.AwayFromZero));
        ocupacao.ApoioDaMedia.Should().Be("média de 2 meses com dado", "a mesma regra nas quatro linhas");
        (Linha(painel, IndicadorDaMeta.Ticket).MediaDosTresMeses, Linha(painel, IndicadorDaMeta.Faltas).MediaDosTresMeses).Should().Be(((decimal?)200m, (decimal?)0m));
        painel.Linhas.Select(l => l.MesesNaMedia).Should().AllBeEquivalentTo(2);

        // No profissional, a mesma regra: a receita é o Faturado dele, R$ 200 em agosto e em outubro. A média é 200, não 133,33
        // (o ÷ 3 de antes, com setembro zerado).
        var dele = Linha(await a.Servico<IMetasDaClinica>().PainelAsync(prof), IndicadorDaMeta.Receita);
        (dele.MediaDosTresMeses, dele.MesesNaMedia, dele.ApoioDaMedia).Should().Be(((decimal?)200m, 2, "média de 2 meses com dado"));
    }

    [FatoComBanco]
    public async Task A_gerencia_define_a_meta_que_vale_ate_mudar_e_a_recomendacao_sai_dela()
    {
        var (a, prof) = await CenarioAsync();
        await using var _ = a;
        var metas = a.Servico<IMetasDaClinica>();
        (await metas.PainelAsync()).Recomendacao.Regra.Should().Be("sem-meta");

        (await metas.DefinirAsync(new MetaInformada(null, new ValoresDaMeta(60m, 15m, 150m, null)))).Sucesso.Should().BeTrue();
        // Duplo clique e a correção: a mesma linha do mês, alterada.
        (await metas.DefinirAsync(new MetaInformada(null, new ValoresDaMeta(1m, 15m, 150m, null)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeMetas>().DefinirAsync(new NovaMetaDeReceita(TipoDeMeta.Mensal, Hoje, 1000m, null))).Sucesso.Should().BeTrue();
        (await a.Banco().Set<MetaDaClinica>().CountAsync()).Should().Be(1);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "metas-da-clinica.definidas")).Should().Be(2);

        var painel = await metas.PainelAsync();
        (painel.Valores, painel.MetaDe, painel.ReceitaDaClinica).Should().Be((new ValoresDaMeta(1m, 15m, 150m, null), (DateOnly?)Mes, (decimal?)1000m));
        Linha(painel, IndicadorDaMeta.Receita).Meta.Should().Be(1000m, "a receita da clínica é a meta de receita do mês, de Indicadores");
        (Linha(painel, IndicadorDaMeta.Faltas).Situacao, Linha(painel, IndicadorDaMeta.Ticket).Situacao, Linha(painel, IndicadorDaMeta.Ocupacao).Situacao)
            .Should().Be((SituacaoDaMeta.Fora, SituacaoDaMeta.Dentro, SituacaoDaMeta.Dentro));
        (painel.Recomendacao.Regra, painel.Recomendacao.Frase, painel.Recomendacao.Href).Should().Be(("faltas", "Faltas em 20%, acima da meta de 15%", "recepcao/rodada"));
        painel.Ritmo.Should().Contain("% da meta");

        // A receita da clínica não se grava aqui; a do profissional, sim.
        var recusa = await metas.DefinirAsync(new MetaInformada(null, new ValoresDaMeta(null, null, null, 5000m)));
        (recusa.Sucesso, recusa.Campo).Should().Be((false, "receita"));
        (await metas.DefinirAsync(new MetaInformada(prof, new ValoresDaMeta(null, 30m, null, 2000m)))).Sucesso.Should().BeTrue();
        var dele = await metas.PainelAsync(prof);
        (dele.Valores.Receita, Linha(dele, IndicadorDaMeta.Receita).Meta, Linha(dele, IndicadorDaMeta.Faltas).Situacao).Should().Be(((decimal?)2000m, (decimal?)2000m, SituacaoDaMeta.Dentro));
        dele.Profissionais.Single().TemMeta.Should().BeTrue();
        (await metas.DefinirAsync(new MetaInformada(Guid.NewGuid(), new ValoresDaMeta(50m, null, null, null)))).Sucesso.Should().BeFalse("profissional que não existe");

        // Dezembro sem meta própria: vale a de novembro, e a tela diz de quando ela é.
        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        var dezembro = await metas.PainelAsync();
        (dezembro.Mes, dezembro.Valores.FaltaMaxima, dezembro.MetaDe, dezembro.ReceitaDaClinica).Should().Be((new DateOnly(2026, 12, 1), (decimal?)15m, (DateOnly?)Mes, (decimal?)null));
    }

    [FatoComBanco]
    public async Task So_a_gerencia_define_so_o_financeiro_ve_e_o_recurso_desligado_fecha()
    {
        var (a, _) = await CenarioAsync();
        await using var __ = a;
        var metas = a.Servico<IMetasDaClinica>();
        var valores = new ValoresDaMeta(70m, 15m, null, null);

        // Financeiro sem a permissão de definir a meta: vê, não grava.
        a.Usuario.Entrar("Camila Financeiro Fictícia", [PermissoesDoFinanceiro.Ver]);
        (await metas.PainelAsync()).PodeDefinir.Should().BeFalse();
        var semPermissao = await metas.DefinirAsync(new MetaInformada(null, valores));
        (semPermissao.Sucesso, semPermissao.Motivo).Should().Be((false, (MotivoDaFalha?)MotivoDaFalha.SemPermissao));
        (await a.Banco().Set<MetaDaClinica>().CountAsync()).Should().Be(0);

        // Recepção (sem ver o financeiro): a visão não abre.
        a.Usuario.Entrar("Joana Recepção Fictícia", [PermissoesDaRecepcao.Ver, PermissoesDaAnalise.DefinirMeta]);
        await FluentActions.Awaiting(() => metas.PainelAsync()).Should().ThrowAsync<UnauthorizedAccessException>();

        // Recurso desligado: nem lê nem grava.
        Gestora(a);
        (await metas.PainelAsync()).PodeDefinir.Should().BeTrue();
        (await a.Servico<IAdministracaoDeRecursos>().MudarAsync(new MudancaPedida(RecursosDaGestaoV111.MetasDaClinica, EscopoDoRecurso.Ambiente, "Production", false, "Teste fictício")))
            .Sucesso.Should().BeTrue();
        await FluentActions.Awaiting(() => metas.PainelAsync()).Should().ThrowAsync<UnauthorizedAccessException>().WithMessage("*desligadas*");
        (await metas.DefinirAsync(new MetaInformada(null, valores))).Sucesso.Should().BeFalse();
        (await a.Banco().Set<MetaDaClinica>().CountAsync()).Should().Be(0);
    }

    private static LinhaDaMeta Linha(PainelDasMetas p, IndicadorDaMeta i) => p.Linhas.Single(l => l.Indicador == i);

    private static decimal? Atual(PainelDasMetas p, IndicadorDaMeta i) => Linha(p, i).Atual;
}
