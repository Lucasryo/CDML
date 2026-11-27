using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// Rodada v86 ("em regras de repasse não aparecem todos os procedimentos"), num PostgreSQL de verdade com dados fictícios: a lista
/// traz os tipos de atendimento, a tabela do particular e os TUSS; e a regra de um tipo vale no repasse do particular, acima da regra
/// "todos". Hoje é quinta, 12/11/2026.
/// </summary>
public class RegraDeRepassePorProcedimentoNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [FatoComBanco]
    public async Task Consulta_a_50_e_retorno_a_30_fixos_dao_valores_diferentes_no_fechamento_e_o_tipo_vence_o_todos()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var gaveta = await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var quemRecebe = await a.ContraparteAsync("Dra. Exemplo Procedimentos", TipoDeContraparte.Profissional);
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Dra. Exemplo Procedimentos", "CRM", "654323", "SP", "225125", "Clínica geral", quemRecebe))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao, PermissoesDasEspecialidades.Configurar]);

        // A clínica: um tipo próprio na agenda e a tabela do particular (consulta, retorno, a sessão e um item com código).
        var agenda = a.Servico<IServicoDaAgenda>();
        var sessao = await a.Servico<IServicoDaMarcacao>().CriarTipoAsync(new DadosDoTipoDeAtendimento("Sessão de psicologia", TipoDeAgendamento.Consulta, 30, null, null, null));
        sessao.Sucesso.Should().BeTrue(sessao.Mensagem);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        foreach (var preco in new[]
                 {
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 300m, new DateOnly(2026, 1, 1)),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Retorno, null, null, "Retorno", 150m, new DateOnly(2026, 1, 1)),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Sessão de psicologia", 120m, new DateOnly(2026, 1, 1), TipoDeAtendimentoId: sessao.Valor),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Exame, null, null, "Exame", 200m, new DateOnly(2026, 1, 1)),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, "90000017", null, "Retirada de pontos", 80m, new DateOnly(2026, 1, 1)),
                 })
        {
            (await tabela.IncluirPrecoAsync(preco)).Sucesso.Should().BeTrue(preco.Descricao);
        }

        (await tabela.DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await agenda.DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Procedimentos", null, new DateOnly(1982, 4, 9),
            RecepcaoNoBancoTests.Cpf("518237464"), SexoDoPaciente.Masculino, "(11) 90000-0004", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;

        // 1. A lista: os tipos, a tabela do particular e (sem convênio aqui) nada de TUSS; "Só o convênio" não mostra tipo.
        var repasses = a.Servico<IServicoDeRepasses>();
        var opcoes = (await repasses.OpcoesParaRegraAsync()).Procedimentos;
        opcoes.Select(o => (o.Descricao, o.Apoio)).Should().Contain([("Consulta", "Tipo de atendimento"), ("Retorno", "Tipo de atendimento"), ("Exame", "Tipo de atendimento"),
            ("Sessão de psicologia", "Tipo de atendimento"), ("Retirada de pontos", "Particular · cód. 90000017")]);
        opcoes.Select(o => o.Codigo).Should().OnlyHaveUniqueItems();
        opcoes.Where(o => o.ValePara(OrigemDaRegra.Convenio)).Should().BeEmpty("a clínica não tem tabela de convênio: só o particular");
        opcoes.Where(o => o.ValePara(OrigemDaRegra.Particular)).Should().HaveCount(opcoes.Count);
        string Valor(string descricao) => opcoes.Single(o => o.Descricao == descricao).Codigo;

        // 2. As regras: 50% em Consulta, R$ 30 fixos em Retorno (pedida com "Vale para = Particular e convênio": tipo só existe no
        //    particular), R$ 45 na Sessão de psicologia. Prova negativa: tipo com "Só o convênio" é recusado; a mesma regra duas vezes, também.
        NovaRegraDeRepasse Regra(string? procedimento, TipoDeRepasse tipo, decimal valor, OrigemDaRegra origem = OrigemDaRegra.Particular) =>
            new(prof, null, procedimento, tipo, valor, BaseDoRepasse.Recebido, new DateOnly(2026, 1, 1), origem);
        foreach (var r in new[]
                 {
                     Regra(Valor("Consulta"), TipoDeRepasse.Percentual, 50m),
                     Regra(Valor("Retorno"), TipoDeRepasse.ValorFixo, 30m, OrigemDaRegra.Todas),
                     Regra(Valor("Sessão de psicologia"), TipoDeRepasse.ValorFixo, 45m),
                 })
        {
            var incluida = await repasses.IncluirRegraAsync(r);
            incluida.Sucesso.Should().BeTrue(incluida.Mensagem);
        }

        (await repasses.IncluirRegraAsync(Regra(Valor("Consulta"), TipoDeRepasse.Percentual, 40m, OrigemDaRegra.Convenio))).Campo.Should().Be("procedimento");
        (await repasses.IncluirRegraAsync(Regra(Valor("Consulta"), TipoDeRepasse.Percentual, 40m))).Campo.Should().Be("vigenteDe", "já há regra para Consulta");
        var lista = await repasses.ListarRegrasAsync();
        lista.Select(l => l.Alcance).Should().BeEquivalentTo(["Particular · Consulta", "Particular · Retorno", "Particular · Sessão de psicologia"]);

        // 3. Os atendimentos de hoje (marcados ontem), pagos no balcão: consulta R$ 300, retorno R$ 150, sessão R$ 120 e exame R$ 200 (os preços da tabela).
        async Task<Guid> MarcarAsync(int hora, TipoDeAgendamento tipo, Guid? tipoDeAtendimento = null)
        {
            var r = await agenda.MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje, new TimeOnly(hora, 0), tipo, null, TipoDeAtendimentoId: tipoDeAtendimento));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor!.AgendamentoId;
        }

        a.Relogio.Hoje = Hoje.AddDays(-1);
        var consulta = await MarcarAsync(8, TipoDeAgendamento.Consulta);
        var retorno = await MarcarAsync(9, TipoDeAgendamento.Retorno);
        var daSessao = await MarcarAsync(10, TipoDeAgendamento.Consulta, sessao.Valor);
        var exame = await MarcarAsync(11, TipoDeAgendamento.Exame);
        a.Relogio.Hoje = Hoje;
        foreach (var ag in new[] { consulta, retorno, daSessao, exame })
        {
            (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0004", null, null))).Sucesso.Should().BeTrue();
            (await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(ag)).Sucesso.Should().BeTrue();
        }

        (await a.Servico<IServicoDoBalcao>().AbrirCaixaAsync(gaveta, 100m)).Sucesso.Should().BeTrue();
        foreach (var (ag, valor) in new[] { (consulta, 300m), (retorno, 150m), (daSessao, 120m), (exame, 200m) })
        {
            var pago = await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(ag, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, valor)], false, Guid.NewGuid()));
            pago.Sucesso.Should().BeTrue(pago.Mensagem);
        }

        // Prova negativa: o exame não tem regra (nem a de Consulta nem a de Retorno valem para ele) e fica de fora.
        var semGeral = (await repasses.CalcularPreviaAsync(prof, 2026, 11))!;
        semGeral.ParticularDeFora.Should().ContainSingle(f => f.MotivoDoParticular == MotivoDoParticularDeFora.SemRegra && f.Valor == 200m);
        semGeral.Producao.Where(l => l.Origem == OrigemDaProducao.Particular).Select(l => (l.AgendamentoId, l.ValorBase, l.Valor)).Should().BeEquivalentTo(new[]
        {
            (consulta, 300m, 150m), // 50% da consulta
            (retorno, 150m, 30m), // R$ 30 fixos no retorno
            (daSessao, 120m, 45m), // o tipo do cadastro vence a natureza (a sessão também é "consulta")
        });

        // Com a regra "todos" (10%), o exame entra por ela; as de tipo continuam valendo acima dela.
        (await repasses.IncluirRegraAsync(Regra(null, TipoDeRepasse.Percentual, 10m))).Sucesso.Should().BeTrue();
        var previa = (await repasses.CalcularPreviaAsync(prof, 2026, 11))!;
        previa.ParticularDeFora.Where(f => f.MotivoDoParticular == MotivoDoParticularDeFora.SemRegra).Should().BeEmpty();
        previa.Producao.Where(l => l.Origem == OrigemDaProducao.Particular).Select(l => (l.AgendamentoId, l.Valor)).Should().BeEquivalentTo(new[]
        {
            (consulta, 150m), (retorno, 30m), (daSessao, 45m), (exame, 20m),
        });

        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        var fechado = await repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(prof, 2026, 11, new DateOnly(2026, 12, 5)));
        fechado.Sucesso.Should().BeTrue(fechado.Mensagem);
        (await repasses.CalcularPreviaAsync(prof, 2026, 11))!.Total.Should().Be(245m, "150 + 30 + 45 + 20");
    }
}
