using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Analise;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Ligacoes;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Analise;

/// <summary>
/// A meta de receita sobre o motor e o PostgreSQL de verdade: definir, alterar com histórico e trilha no mesmo salvamento,
/// permissão, a receita contra a meta, a aba, o aviso da fila do Início e a ligação dos Indicadores. Hoje: 12/11/2026 (quinta).
/// </summary>
public class MetaDeReceitaNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [FatoComBanco]
    public async Task Definir_e_alterar_guardam_o_historico_e_a_trilha_no_mesmo_salvamento()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        var metas = a.Servico<IServicoDeMetas>();

        (await metas.DefinirAsync(new NovaMetaDeReceita(TipoDeMeta.Mensal, Hoje, 132000m, null))).Sucesso.Should().BeTrue();

        var semMotivo = await a.Servico<IServicoDeMetas>().DefinirAsync(new NovaMetaDeReceita(TipoDeMeta.Mensal, new DateOnly(2026, 11, 30), 120000m, null));
        (semMotivo.Sucesso, semMotivo.Campo, semMotivo.Motivo).Should().Be((false, "motivo", MotivoDaFalha.Regra));

        a.Usuario.Entrar("Outra Gerente", UsuarioFalso.TodasAsPermissoes);
        (await a.Servico<IServicoDeMetas>().DefinirAsync(new NovaMetaDeReceita(TipoDeMeta.Mensal, Hoje, 120000m, "Agenda reduzida pelo feriado"))).Sucesso.Should().BeTrue();

        var banco = a.Banco();
        var meta = await banco.Set<MetaDeReceita>().SingleAsync();
        (meta.Valor, meta.Inicio, meta.Fim, meta.DefinidaPorNome, meta.AlteradaPorNome).Should().Be((120000m, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), "Renata Gestora", "Outra Gerente"));
        var historico = await banco.Set<AlteracaoDeMetaDeReceita>().OrderBy(h => h.Em).ThenBy(h => h.ValorAnterior.HasValue).ToListAsync();
        historico.Select(h => (h.ValorAnterior, h.ValorNovo, h.Motivo, h.PorNome)).Should().Equal(
            ((decimal?)null, 132000m, (string?)null, "Renata Gestora"),
            ((decimal?)132000m, 120000m, "Agenda reduzida pelo feriado", "Outra Gerente"));
        var trilha = await banco.Set<RegistroDeAuditoria>().Where(r => r.Entidade == nameof(MetaDeReceita)).OrderBy(r => r.Id).ToListAsync();
        trilha.Select(r => (r.Acao, r.UsuarioNome, r.Motivo)).Should().Equal(("meta.definida", "Renata Gestora", (string?)null), ("meta.alterada", "Outra Gerente", "Agenda reduzida pelo feriado"));
        trilha[1].Resumo.Should().Be("Meta de novembro de 2026 alterada de R$ 132.000,00 para R$ 120.000,00");

        var lida = await a.Servico<IServicoDeMetas>().MetaDoPeriodoAsync(TipoDeMeta.Mensal, Hoje);
        (lida.Valor, lida.Historico.Count, lida.Historico[0].Para).Should().Be(((decimal?)120000m, 2, 120000m));
    }

    [FatoComBanco]
    public async Task So_quem_tem_a_permissao_define_e_quem_ve_os_indicadores_le()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        a.Usuario.EntrarComoFinanceiro();
        var r = await a.Servico<IServicoDeMetas>().DefinirAsync(new NovaMetaDeReceita(TipoDeMeta.Semanal, Hoje, 30000m, null));
        (r.Sucesso, r.Motivo, r.Mensagem).Should().Be((false, MotivoDaFalha.SemPermissao, ServicoDeMetas.FraseSemPermissaoDeDefinir));
        (await a.Banco().Set<MetaDeReceita>().AnyAsync()).Should().BeFalse();
        (await a.Servico<IServicoDeMetas>().MetasQueFaltamAsync()).Should().BeEmpty("quem não pode definir não recebe o aviso");
        (await a.Servico<IServicoDeMetas>().MetaDoPeriodoAsync(TipoDeMeta.Mensal, Hoje)).Valor.Should().BeNull();

        a.Usuario.Entrar("Sem Acesso", []);
        var ler = () => a.Servico<IServicoDeMetas>().MetaDoPeriodoAsync(TipoDeMeta.Mensal, Hoje);
        await ler.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [FatoComBanco]
    public async Task Duas_definicoes_do_mesmo_periodo_ao_mesmo_tempo_gravam_uma_so()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        var r = await Task.WhenAll(
            a.Servico<IServicoDeMetas>().DefinirAsync(new NovaMetaDeReceita(TipoDeMeta.Semanal, Hoje, 30000m, null)),
            a.Servico<IServicoDeMetas>().DefinirAsync(new NovaMetaDeReceita(TipoDeMeta.Semanal, Hoje, 31000m, null)));
        r.Count(x => x.Sucesso).Should().BeGreaterThanOrEqualTo(1);
        (await a.Banco().Set<MetaDeReceita>().CountAsync()).Should().Be(1);
        // Quem perde a corrida ou bate no índice único (conflito), ou chega depois e vê a meta da outra: aí é uma
        // alteração sem motivo, que a regra recusa. As duas respostas dizem a verdade; o que não pode é gravar duas.
        r.Where(x => !x.Sucesso).Should().AllSatisfy(x => x.Motivo.Should().BeOneOf(MotivoDaFalha.Conflito, MotivoDaFalha.Regra));
    }

    [FatoComBanco]
    public async Task Receita_contra_a_meta_usa_o_mesmo_entrou_dos_indicadores_e_o_aviso_vai_para_a_fila()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var conta = await a.ContaAsync("Banco Fictício · movimento");
        var consulta = await a.CategoriaAsync("1.01");
        var paciente = await a.ContraparteAsync("Paciente Fictícia Meta");
        var (_, p1) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta", null, consulta, new DateOnly(2026, 11, 1), [new ParcelaInformada(1000m, new DateOnly(2026, 11, 3))]));
        var (_, p2) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Exame", null, consulta, new DateOnly(2026, 11, 1), [new ParcelaInformada(600m, new DateOnly(2026, 11, 10))]));
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(p1, conta, new DateOnly(2026, 11, 3), 1000m))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(p2, conta, new DateOnly(2026, 11, 10), 600m))).Sucesso.Should().BeTrue();

        // Sem meta: nenhum percentual; o aviso do mês vai para a fila; o da semana não (a clínica nunca usou meta semanal).
        var sem = await a.Servico<IServicoDeMetas>().ReceitaSobreAMetaAsync(TipoDeMeta.Mensal);
        (sem.Realizado, sem.Progresso, sem.Meta.Valor).Should().Be((1600m, (ProgressoDaMeta?)null, (decimal?)null));
        (await a.Servico<IServicoDeMetas>().MetasQueFaltamAsync()).Select(m => m.Tipo).Should().Equal(TipoDeMeta.Mensal);
        var painel = await new PainelSobreOMotor(a.Servico<IConsultasDoFinanceiro>(), a.Servico<IServicoDeMetas>()).LerAsync(2026, 11);
        painel.Pendencias[^1].Should().Be(new CDML.Web.Contratos.Pendencia("atencao", "Meta", "Novembro sem meta de receita. Meta mensal, de 01/11 a 30/11.", null, "Definir meta",
            "indicadores?definir=mensal", 1, "Novembro sem meta de receita", "Meta mensal, de 01/11 a 30/11"));

        (await a.Servico<IServicoDeMetas>().DefinirAsync(new NovaMetaDeReceita(TipoDeMeta.Mensal, Hoje, 5000m, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeMetas>().DefinirAsync(new NovaMetaDeReceita(TipoDeMeta.Semanal, new DateOnly(2026, 11, 2), 900m, null))).Sucesso.Should().BeFalse("a semana de 02 a 08/11 já terminou");
        (await a.Servico<IServicoDeMetas>().DefinirAsync(new NovaMetaDeReceita(TipoDeMeta.Semanal, Hoje, 1000m, null))).Sucesso.Should().BeTrue();

        var mes = await a.Servico<IServicoDeMetas>().ReceitaSobreAMetaAsync(TipoDeMeta.Mensal);
        var entrou = (await a.Servico<ILeiturasDoPainel>().SerieAsync(new DateOnly(2026, 11, 1), Hoje)).TotalRecebido;
        mes.Realizado.Should().Be(entrou, "o realizado é o mesmo 'Entrou' dos Indicadores");
        // 12 a 30/11 no calendário de teste (sem 15 e 20/11): 12, 13, 16–19, 23–27, 30 = 12 dias úteis; 3.400 / 12 = 283,333… → 283,34.
        mes.Progresso.Should().Be(new ProgressoDaMeta(5000m, 1600m, 32, 3400m, 12, 283.34m, 19));
        mes.Progresso!.EsperadoAteHoje.Should().Be(36, "7 dos 19 dias úteis de novembro já passaram (3 a 11/11, sem o feriado de 02/11): 36,8 %, para baixo");
        var semana = await a.Servico<IServicoDeMetas>().ReceitaSobreAMetaAsync(TipoDeMeta.Semanal);
        (semana.Meta.Inicio, semana.Realizado, semana.Progresso!.Percentual).Should().Be((new DateOnly(2026, 11, 9), 600m, 60));

        var fatias = await a.Servico<IServicoDeMetas>().RealizadoContraAMetaAsync(PeriodoDaAnalise.Mes);
        fatias.Select(f => (f.Inicio, f.Realizado, f.Meta, f.Percentual)).Should().Equal(
            (new DateOnly(2026, 10, 26), 0m, (decimal?)null, (int?)null),
            (new DateOnly(2026, 11, 2), 1000m, (decimal?)null, (int?)null),
            (new DateOnly(2026, 11, 9), 600m, (decimal?)1000m, (int?)60),
            (new DateOnly(2026, 11, 16), 0m, (decimal?)null, (int?)null),
            (new DateOnly(2026, 11, 23), 0m, (decimal?)null, (int?)null),
            (new DateOnly(2026, 11, 30), 0m, (decimal?)null, (int?)null));
        (await a.Servico<IServicoDeMetas>().MetasQueFaltamAsync()).Should().BeEmpty();

        // A ligação dos Indicadores: Mês traz o cartão mensal; Semana, o semanal; Ano não tem cartão, só a aba por mês.
        var regua = new BancoDaPrevia(a.Servico<IRelogio>()).Regua;
        IndicadoresSobreOMotor Tela() => new(a.Servico<ILeiturasDoPainel>(), new ConsultasDaCobranca(regua.Repositorio, regua.Titulos, regua.Clinica, regua.Email, regua.Calendario, a.Servico<IRelogio>()),
            a.Servico<IConsultasDoFaturamento>(), a.Servico<IUsuarioAtual>(), a.Servico<IRelogio>(), a.Servico<IServicoDeMetas>());
        var noMes = await Tela().LerAsync(PeriodoDaAnalise.Mes);
        (noMes.Meta!.Progresso!.Percentual, noMes.PodeDefinirMeta, noMes.ContraAMeta!.Count).Should().Be((32, true, 6));
        (await Tela().LerAsync(PeriodoDaAnalise.Semana)).Meta!.Meta.Tipo.Should().Be(TipoDeMeta.Semanal);
        var noAno = await Tela().LerAsync(PeriodoDaAnalise.Ano);
        (noAno.Meta, noAno.ContraAMeta!.Count, noAno.ContraAMeta[10].Meta).Should().Be(((ReceitaSobreAMeta?)null, 12, (decimal?)5000m));

        var alterou = await Tela().DefinirMetaAsync(TipoDeMeta.Mensal, 6000m, null);
        (alterou.Ok, alterou.Erro("Motivo")).Should().Be((false, "Diga por que a meta mudou (por exemplo, \"agenda reduzida por feriado\"). Fica no histórico."));
        (await Tela().DefinirMetaAsync(TipoDeMeta.Mensal, null, null)).Erro("Valor").Should().NotBeNull();
        (await Tela().DefinirMetaAsync(TipoDeMeta.Mensal, 6000m, "Campanha de exames")).Ok.Should().BeTrue();

        a.Usuario.EntrarComoQuemSoFatura();
        var perfilFaturamento = await Tela().LerAsync(PeriodoDaAnalise.Mes);
        (perfilFaturamento.Meta is not null, perfilFaturamento.PodeDefinirMeta).Should().Be((true, false), "o perfil Faturamento vê o financeiro, mas não define a meta");

        a.Usuario.Entrar("Só Vê Faturamento", [PermissoesDoFaturamento.Ver]);
        var soFaturamento = await Tela().LerAsync(PeriodoDaAnalise.Mes);
        soFaturamento.Meta.Should().BeNull("a receita é do financeiro");
        soFaturamento.ContraAMeta.Should().BeNull();
        soFaturamento.PodeDefinirMeta.Should().BeFalse();
    }
}
