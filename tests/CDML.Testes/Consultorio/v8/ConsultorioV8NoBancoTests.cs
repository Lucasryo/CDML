using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio.V8;

/// <summary>
/// O consultório v8 sobre o motor e um PostgreSQL de verdade (dados fictícios): procedimentos que somam no balcão, retorno em N
/// dias que a recepção vê, sinais vitais no tempo (com IMC e glicemia) só para o profissional, a agenda do próprio médico
/// (bloqueio e ausência que a Mesa da recepção vê) e o resumo do dia. Hoje é quinta, 12/11/2026, 10h.
/// </summary>
public class ConsultorioV8NoBancoTests
{
    private const string Consulta = "10101012";
    private const string Curativo = "30101310";
    private const string Ecg = "40101010";
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly decimal[] ImcEsperado = [32.2m, 31.3m];

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.Chamar, PermissoesDaRecepcao.VerPainel, PermissoesDaRecepcao.ReceberNoBalcao,
        PermissoesDaRecepcao.RegistrarImprevisto, PermissoesDasPendencias.RetornosDevidos,
    ];

    private static readonly string[] DoProfissional =
    [
        PermissoesDaRecepcao.VerPropriaAgenda, PermissoesDaRecepcao.Chamar, PermissoesDoConsultorio.Atender, PermissoesDoConsultorio.VerProntuario,
    ];

    private static readonly EvolucaoInformada Texto = new("Curativo", null, null, "Ferida limpa, curativo feito.", null);

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Usuario, Guid Paciente, Guid Convenio);

    private static ServicoDoConsultorio Atos(AmbienteComBanco a) =>
        new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Arquivos, new CobrancaComProcedimentos());

    private static ServicoDoAtendimentoV8 V8(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

    private static ServicoDaAgendaDoMedico Agenda(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

    private static void Recepcao(Cenario c) => c.A.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());

    private static void Dra(Cenario c) => c.A.Usuario.Entrar("Dra. Ana Exemplo", DoProfissional, c.Usuario);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var contraparte = await a.ContraparteAsync("Convênio Delta Exemplo", TipoDeContraparte.Convenio);
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "765431", await a.CategoriaAsync("1.03")))).Valor;
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Ana Exemplo", "CRM", "112234", "SP", "225125", "Clínica geral"))).Valor;
        var perfil = new Perfil("Profissional v8", false, PerfilDePartida.Profissional, DoProfissional);
        var usuario = new Usuario("Dra. Ana Exemplo", "dra.ana.v8@clinica.exemplo", perfil.Id, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var banco = a.Banco();
        banco.Add(perfil);
        banco.Add(usuario);
        await banco.SaveChangesAsync();

        // A tabela do particular: a consulta (R$ 280,00) e dois procedimentos com código.
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 280m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, Curativo, null, "Curativo simples", 45.5m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Exame, Ecg, null, "Eletrocardiograma", 62.9m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();

        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar, async () => { (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, Consulta, usuario.Id))).Sucesso.Should().BeTrue(); }); // ligar é do Master (dono, 19/11)
        var paciente = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Marta Exemplo Siqueira", null, new DateOnly(1971, 3, 9), null,
            SexoDoPaciente.Feminino, "(11) 90000-0071", null, null, null, false, false, false, null, null, null, null, null, null));
        paciente.Sucesso.Should().BeTrue(paciente.Mensagem);
        return new Cenario(a, prof, usuario.Id, paciente.Valor, convenio);
    }

    private static async Task<Guid> MarcarAsync(Cenario c, DateOnly dia, int hora, Guid? convenio = null)
    {
        Recepcao(c);
        var marcado = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, convenio));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        return marcado.Valor!.AgendamentoId;
    }

    private static async Task<(Guid Agendamento, Guid Atendimento)> EmAtendimentoAsync(Cenario c, int hora, Guid? convenio = null)
    {
        var ag = await MarcarAsync(c, Hoje, hora, convenio);
        (await c.A.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0071", null, null))).Sucesso.Should().BeTrue();
        Dra(c);
        var id = await Atos(c.A).IniciarAsync(ag);
        id.Sucesso.Should().BeTrue(id.Mensagem);
        return (ag, id.Valor);
    }

    [FatoComBancoV8]
    public async Task Procedimentos_marcados_somam_na_finalizacao_e_o_balcao_propoe_o_mesmo_total()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (ag, id) = await EmAtendimentoAsync(c, 13);

        var opcoes = await V8(a).ProcedimentosDaTabelaAsync();
        opcoes.Select(o => (o.Codigo, o.Valor)).Should().BeEquivalentTo([(Curativo, 45.5m), (Ecg, 62.9m)], "só o que tem código de procedimento; a consulta entra sozinha");
        var curativo = opcoes.Single(o => o.Codigo == Curativo).PrecoId;
        var ecg = opcoes.Single(o => o.Codigo == Ecg).PrecoId;

        (await V8(a).MarcarProcedimentoAsync(id, curativo, 0)).Mensagem.Should().Contain("quantidade vai de 1 a 20");
        (await V8(a).MarcarProcedimentoAsync(id, curativo, 2)).Sucesso.Should().BeTrue();
        var errado = (await V8(a).MarcarProcedimentoAsync(id, ecg, 1)).Valor;
        (await V8(a).ContaAsync(id))!.Total.Should().Be(280m + 91m + 62.9m);
        (await V8(a).RemoverProcedimentoAsync(id, errado)).Sucesso.Should().BeTrue();
        (await a.Banco().Set<ProcedimentoNoAtendimento>().CountAsync()).Should().Be(2, "o procedimento tirado fica guardado, como removido");

        var conta = (await V8(a).ContaAsync(id))!;
        (conta.Consulta, conta.Procedimentos.Single().Descricao, conta.Procedimentos.Single().Valor, conta.Total).Should().Be((280m, "Curativo simples", 91m, 371m));

        var fim = await Atos(a).FinalizarAsync(id, Texto);
        fim.Sucesso.Should().BeTrue(fim.Mensagem);
        fim.Valor!.Cobranca!.ValorDaTabela.Should().Be(371m);
        fim.Valor.Cobranca.Frase.Should().Be("A receber no balcão: R$ 371,00 (Consulta em consultório + Curativo simples × 2).");
        (await V8(a).MarcarProcedimentoAsync(id, curativo, 1)).Mensagem.Should().Contain("já foi finalizado", "finalizado, o balcão cobra o que estava marcado");

        Recepcao(c);
        var noBalcao = (await a.Servico<IServicoDoBalcao>().CobrancaAsync(ag))!;
        noBalcao.ValorSugerido.Should().Be(371m, "o balcão propõe a consulta mais os procedimentos, pela mesma conta");
    }

    [FatoComBancoV8]
    public async Task Finalizar_nao_manda_cobranca_ao_balcao_lanca_so_o_que_ficou_devendo_para_receber_na_saida()
    {
        // Rodada v13: nada foi pago antes (nem ao marcar, nem na chegada) e o médico acrescentou um curativo. O finalizar lança,
        // no mesmo salvamento, a conta do que ficou devendo (porta do Financeiro), e a frase diz que se recebe na saída.
        var c = await CenarioAsync();
        await using var a = c.A;
        var (id2, id) = await EmAtendimentoAsync(c, 14);
        var curativo = (await V8(a).ProcedimentosDaTabelaAsync()).Single(o => o.Codigo == Curativo).PrecoId;
        (await V8(a).MarcarProcedimentoAsync(id, curativo, 1)).Sucesso.Should().BeTrue();
        // O balcão com a categoria da receita configurada (sem ela, a porta não lança e o balcão cobra o todo na saída).
        var banco = a.Banco();
        var config = await banco.Set<ConfiguracaoDoBalcao>().SingleOrDefaultAsync(x => x.Id == ConfiguracaoDoBalcao.IdUnico);
        if (config is null) { config = ConfiguracaoDoBalcao.Padrao(); banco.Add(config); }
        a.Usuario.EntrarComoGestor();
        var receita = await a.CategoriaAsync("1.01");
        Dra(c);
        config.Definir(null, null, receita, new CDML.Dominio.Financeiro.Autor(null, "Gestora Exemplo"), a.Relogio.Agora);
        await banco.SaveChangesAsync();
        var titulosAntes = await a.Banco().Set<CDML.Dominio.Financeiro.Titulo>().CountAsync();

        // Pelo registro (como em produção): o consultório e a porta do balcão no MESMO escopo, o mesmo salvamento.
        var comConta = a.Servico<IServicoDoConsultorio>();
        var fim = await comConta.FinalizarAsync(id, Texto);
        fim.Sucesso.Should().BeTrue(fim.Mensagem);
        fim.Valor!.Cobranca!.ValorDaTabela.Should().Be(280m + 45.5m, "a consulta e o curativo, nada pago antes");
        fim.Valor.Cobranca.Frase.Should().Be("R$ 325,50 a receber na saída, na recepção.");
        // Regra nova (26/11/2026): a conta prevista da consulta já nasceu na chegada; o finalizar soma o curativo NELA (uma cobrança
        // só no balcão, sem duplicar), e a frase do médico diz o total em aberto, a consulta mais o extra.
        (await a.Banco().Set<CDML.Dominio.Financeiro.Titulo>().CountAsync()).Should().Be(titulosAntes, "o extra soma na conta da chegada, não abre outra");
        var conta = await a.Banco().Set<CDML.Dominio.Financeiro.Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.ChaveDeOrigem == ServicoDoBalcao.ChaveDoAtendimento(id2));
        conta.Parcelas.Sum(p => p.Saldo).Should().Be(325.5m);
    }

    [FatoComBancoV8]
    public async Task Convenio_nao_marca_procedimento_no_balcao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (_, id) = await EmAtendimentoAsync(c, 10, c.Convenio);
        var preco = (await V8(a).ProcedimentosDaTabelaAsync())[0].PrecoId;
        (await V8(a).MarcarProcedimentoAsync(id, preco, 1)).Mensagem.Should().Contain("vai na guia");
        (await V8(a).ContaAsync(id))!.Particular.Should().BeFalse();
    }

    [FatoComBancoV8]
    public async Task Retorno_em_N_dias_vira_retorno_devido_que_a_recepcao_ve_e_nao_se_pede_duas_vezes()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (_, id) = await EmAtendimentoAsync(c, 11);

        (await V8(a).PedirRetornoAsync(id, new RetornoInformado(null, null))).Mensagem.Should().Contain("em quantos dias");
        var r = await V8(a).PedirRetornoAsync(id, new RetornoInformado(30, "Trazer o hemograma."));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await V8(a).PedirRetornoAsync(id, new RetornoInformado(15, null))).Mensagem.Should().Contain("já foi pedido");
        var pedido = (await V8(a).RetornoAsync(id))!;
        (pedido.EmDias, pedido.APartirDe, pedido.Prazo).Should().Be((30, Hoje.AddDays(23), Hoje.AddDays(37)));

        Recepcao(c);
        var naRecepcao = (await a.Servico<IServicoDasPendencias>().RetornosAsync(false)).Single();
        (naRecepcao.RetornoId, naRecepcao.Origem, naRecepcao.Paciente).Should().Be((r.Valor, OrigemDoRetorno.PedidoDoProfissional, "Marta Exemplo Siqueira"));
    }

    [FatoComBancoV8]
    public async Task Sinais_no_tempo_com_imc_e_glicemia_so_para_o_profissional()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (_, primeiro) = await EmAtendimentoAsync(c, 15);
        (await Atos(a).SalvarEvolucaoAsync(primeiro, new EvolucaoInformada(null, null, new SinaisVitais(150, 95, null, null, null, 82.4m, 160), null, null))).Sucesso.Should().BeTrue();
        (await V8(a).RegistrarGlicemiaAsync(primeiro, 5000, true)).Mensagem.Should().Contain("de 10 a 1000 mg/dL");
        (await V8(a).RegistrarGlicemiaAsync(primeiro, 132, true)).Sucesso.Should().BeTrue();
        (await Atos(a).FinalizarAsync(primeiro, new EvolucaoInformada(null, null, new SinaisVitais(150, 95, null, null, null, 82.4m, 160), "Controle de pressão.", null))).Sucesso.Should().BeTrue();
        var (_, segundo) = await EmAtendimentoAsync(c, 16);
        (await Atos(a).SalvarEvolucaoAsync(segundo, new EvolucaoInformada(null, null, new SinaisVitais(138, 88, null, null, null, 80.1m, null), null, null))).Sucesso.Should().BeTrue();

        var s = (await V8(a).SinaisNoTempoAsync(c.Paciente))!;
        s.Peso.Select(p => p.Valor).Should().Equal(82.4m, 80.1m);
        s.Imc.Select(p => p.Valor).Should().Equal(ImcEsperado, "a altura medida antes vale para o IMC seguinte");
        s.Pressao.Select(p => (p.Valor, p.Valor2)).Should().Equal((150m, (decimal?)95m), (138m, (decimal?)88m));
        s.Glicemia.Single().Should().Match<PontoDeSinal>(p => p.Valor == 132m && p.Nota == "em jejum");

        Recepcao(c);
        (await V8(a).SinaisNoTempoAsync(c.Paciente)).Should().BeNull("sinais vitais são prontuário: a recepção não lê");
    }

    [FatoComBancoV8]
    public async Task Medico_bloqueia_horario_avisa_ausencia_que_a_mesa_ve_e_fecha_o_dia_com_o_resumo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var amanha = Hoje.AddDays(1);
        var afetado = await MarcarAsync(c, amanha, 15);

        Dra(c);
        (await Agenda(a).BloquearAsync(new BloqueioInformado(Hoje.AddDays(-1), null, null, null, "Congresso"))).Mensagem.Should().Contain("de hoje em diante");
        var bloqueio = await Agenda(a).BloquearAsync(new BloqueioInformado(Hoje.AddDays(7), Hoje.AddDays(8), null, null, "Congresso de cardiologia"));
        bloqueio.Sucesso.Should().BeTrue(bloqueio.Mensagem);
        (await Agenda(a).BloqueiosAsync()).Should().ContainSingle(b => b.Motivo == "Congresso de cardiologia" && !b.DaClinica);
        (await Agenda(a).TirarBloqueioAsync(bloqueio.Valor)).Sucesso.Should().BeTrue();
        (await Agenda(a).BloqueiosAsync()).Should().BeEmpty();

        var ausencia = new AusenciaInformada(amanha, TipoDeImprevisto.SaiAntes, new TimeOnly(14, 0), "Consulta médica pessoal");
        var previsao = (await Agenda(a).PreverAusenciaAsync(ausencia)).Valor!;
        previsao.Pacientes.Single().Should().Match<PacienteDaAusencia>(p => p.AgendamentoId == afetado && p.Paciente == "Marta Exemplo Siqueira");
        (await Agenda(a).AvisarAusenciaAsync(ausencia)).Sucesso.Should().BeTrue();
        (await Agenda(a).AvisarAusenciaAsync(ausencia)).Mensagem.Should().Contain("já avisou");
        (await Agenda(a).AusenciasAsync()).Single().Should().Match<AusenciaNaMinhaAgenda>(x => x.Afetados == 1 && x.Pendentes == 1 && x.Aberta);
        (await Agenda(a).BloqueiosAsync()).Should().ContainSingle(b => b.HoraDe == new TimeOnly(14, 0), "a agenda fecha no período, no mesmo salvamento");

        Recepcao(c);
        var mesa = await a.Servico<IServicoDaMesa>().MesaAsync(amanha);
        mesa.Imprevistos.Should().ContainSingle("a recepção vê o aviso na Mesa, com o paciente afetado para avisar e decidir");

        // O dia de hoje: um atendido com receita e procedimento, uma falta.
        var (_, atendido) = await EmAtendimentoAsync(c, 13);
        (await Atos(a).PrescreverAsync(atendido, ["Paracetamol 750 mg, 1 comprimido de 8/8 h por 3 dias"], null)).Sucesso.Should().BeTrue();
        (await V8(a).MarcarProcedimentoAsync(atendido, (await V8(a).ProcedimentosDaTabelaAsync())[0].PrecoId, 1)).Sucesso.Should().BeTrue();
        (await Atos(a).FinalizarAsync(atendido, Texto)).Sucesso.Should().BeTrue();
        var falta = await MarcarAsync(c, Hoje, 10);
        (await a.Servico<IServicoDoAtendimento>().RegistrarFaltaAsync(falta)).Sucesso.Should().BeTrue();

        Dra(c);
        var resumo = (await Agenda(a).ResumoDoDiaAsync()).Valor!;
        (resumo.Atendidos, resumo.Faltas, resumo.Receitas, resumo.Procedimentos, resumo.Documentos).Should().Be((1, 1, 1, 1, 1));

        Recepcao(c);
        (await Agenda(a).ResumoDoDiaAsync()).Sucesso.Should().BeFalse("sem profissional ligado, não há o próprio dia");
    }
}
