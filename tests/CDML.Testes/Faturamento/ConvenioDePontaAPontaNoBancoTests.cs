using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Contas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Faturamento;

/// <summary>
/// v107 (defeito da produção, 03/12/2026): o paciente de convênio do médico do ultrassom, do balcão ao dinheiro do convênio, num
/// PostgreSQL de verdade com dados fictícios. O atendimento de convênio não cobra no balcão; ao o médico finalizar, a guia nasce
/// (antes, só o "atendido" da recepção a criava; o finalizar do consultório deixava "pendente" com uma frase vaga). Sem o código do
/// procedimento, vira "atendimento sem guia" com o motivo claro, e o faturamento completa o código e cria a guia. Depois: pronta,
/// registrada no portal (vira a conta a receber do convênio, categoria Convênios) e recebida em Contas a receber.
/// </summary>
public class ConvenioDePontaAPontaNoBancoTests
{
    private const string Ultrassom = "40999901"; // código fictício do exame
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.Chamar, PermissoesDaRecepcao.ReceberNoBalcao,
    ];

    private static readonly string[] DoProfissional =
    [
        PermissoesDaRecepcao.VerPropriaAgenda, PermissoesDaRecepcao.Chamar, PermissoesDoConsultorio.Atender, PermissoesDoConsultorio.VerProntuario,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Usuario, Guid Paciente, Guid Convenio, Guid TipoSemCodigo);

    private static void Recepcao(AmbienteComBanco a) => a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        a.Usuario.EntrarComoGestor();
        var contraparte = await a.ContraparteAsync("Operadora Exemplo Saúde", TipoDeContraparte.Convenio);
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "765432", await a.CategoriaAsync("1.03")))).Valor;
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio, Ultrassom, "Ultrassom fictício", 120m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dr. Exemplo Ultrassom", "CRM", "778899", "SP", "225125", "Clínica geral"))).Valor;
        var perfil = new Perfil("Profissional Ultrassom", false, PerfilDePartida.Profissional, DoProfissional);
        var usuario = new Usuario("Dr. Exemplo Ultrassom", "ultrassom@clinica.exemplo", perfil.Id, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var tipo = TipoDeAtendimentoDaAgenda.Criar("Ultrassom exemplo", TipoDeAgendamento.Exame, 30, null, null, null, new Autor(null, "Teste"), DateTimeOffset.UtcNow);
        var banco = a.Banco();
        banco.AddRange(perfil, usuario, tipo);
        await banco.SaveChangesAsync();
        Recepcao(a);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        await a.Usuario.ComAsync(PermissoesDoAcesso.Gerenciar, async () =>
            (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", usuario.Id))).Sucesso.Should().BeTrue());
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Convênio", null, new DateOnly(1985, 4, 2), null,
            SexoDoPaciente.Feminino, "(11) 90000-0003", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        (await a.Servico<IServicoDePacientes>().IncluirCarteirinhaAsync(paciente, convenio, "OPER-0001", new DateOnly(2027, 12, 31))).Sucesso.Should().BeTrue();
        return new Cenario(a, prof, usuario.Id, paciente, convenio, tipo.Id);
    }

    /// <summary>Marca o exame de convênio, registra a chegada e devolve o Id. Sem tipo e sem código: o caso que veio da importação.</summary>
    private static async Task<Guid> ExameDeConvenioAsync(Cenario c, int hora, Guid? tipo)
    {
        Recepcao(c.A);
        var m = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(hora, 0),
            TipoDeAgendamento.Exame, c.Convenio, TipoDeAtendimentoId: tipo));
        m.Sucesso.Should().BeTrue(m.Mensagem);
        (await c.A.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(m.Valor!.AgendamentoId, new ConferenciaDaChegada("(11) 90000-0003", "OPER-0001", null))).Sucesso.Should().BeTrue();
        return m.Valor.AgendamentoId;
    }

    private static async Task<AtendimentoFinalizado> FinalizarNoConsultorioAsync(Cenario c, Guid ag)
    {
        c.A.Usuario.Entrar("Dr. Exemplo Ultrassom", DoProfissional, c.Usuario);
        var consultorio = c.A.Servico<IServicoDoConsultorio>();
        var id = (await consultorio.IniciarAsync(ag)).Valor;
        var fim = await consultorio.FinalizarAsync(id, new EvolucaoInformada(null, null, null, "Exame realizado (texto fictício).", null));
        fim.Sucesso.Should().BeTrue(fim.Mensagem);
        return fim.Valor!;
    }

    [FatoComBanco]
    public async Task Convenio_nao_cobra_no_balcao_a_guia_nasce_ao_finalizar_ou_fica_sem_guia_com_motivo_e_o_dinheiro_chega_em_contas_a_receber()
    {
        var c = await CenarioAsync();
        await using var a = c.A;

        // 1. O caso da produção: exame de convênio sem tipo e sem código. O balcão não cobra; o médico finaliza; a guia fica "sem guia",
        //    com o motivo que diz o que falta e onde completar (nunca some em silêncio).
        var semCodigo = await ExameDeConvenioAsync(c, 11, tipo: null);
        Recepcao(a);
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(semCodigo))!.Impedimento.Should().Contain("convênio", "atendimento de convênio não se cobra no balcão");
        var fim = await FinalizarNoConsultorioAsync(c, semCodigo);
        (fim.Cobranca, fim.Frase).Should().Be(((CobrancaDoAtendimento?)null, "Atendimento finalizado. A guia do convênio segue com o faturamento: você não precisa fazer mais nada."));
        var ag = await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == semCodigo);
        (ag.Situacao, ag.Guia).Should().Be((SituacaoDoAgendamento.Atendido, GuiaDoAtendimento.Pendente));
        ag.MotivoDaGuiaPendente.Should().StartWith("Falta o código do procedimento do exame").And.Contain("Convênios › Sem guia");
        (await a.Banco().Set<Titulo>().AnyAsync(t => t.ChaveDeOrigem == ServicoDoBalcao.ChaveDoAtendimento(semCodigo))).Should().BeFalse("nada a receber no balcão");

        // 2. O faturamento vê em Convênios › Sem guia, completa o código e cria a guia. Código errado: diz o que falta, nada nasce.
        a.Usuario.EntrarComoQuemSoFatura();
        var pendente = (await a.Servico<IConsultasDaRecepcao>().AtendimentosSemGuiaAsync()).Single();
        (pendente.AgendamentoId, pendente.Convenio).Should().Be((semCodigo, "Operadora Exemplo Saúde"));
        var atendimento = a.Servico<IServicoDoAtendimento>();
        (await atendimento.CriarGuiaPendenteAsync(semCodigo)).Valor!.Guia.Should().Be(GuiaDoAtendimento.Pendente, "sem o código, continua sem guia");
        (await atendimento.CriarGuiaPendenteAsync(semCodigo, "123")).Campo.Should().Be("procedimento");
        (await a.Banco().Set<Guia>().CountAsync()).Should().Be(0);
        var criada = await atendimento.CriarGuiaPendenteAsync(semCodigo, "40.999.901");
        criada.Sucesso.Should().BeTrue(criada.Mensagem);
        criada.Valor!.Guia.Should().Be(GuiaDoAtendimento.Enviada);
        (await a.Servico<IConsultasDaRecepcao>().AtendimentosSemGuiaAsync()).Should().BeEmpty();
        (await atendimento.CriarGuiaPendenteAsync(semCodigo, Ultrassom)).Mensagem.Should().Contain("já foi criada", "o clique repetido não cria outra guia");

        // 3. O exame marcado por um tipo que ganhou o código DEPOIS de marcar (Serviços e preços): o finalizar já cria a guia com ele.
        var comTipo = await ExameDeConvenioAsync(c, 14, c.TipoSemCodigo);
        var banco = a.Banco();
        var tipo = await banco.Set<TipoDeAtendimentoDaAgenda>().SingleAsync(t => t.Id == c.TipoSemCodigo);
        tipo.Alterar(tipo.Nome, tipo.Natureza, tipo.DuracaoEmMinutos, null, Ultrassom, null, new Autor(null, "Teste"), DateTimeOffset.UtcNow);
        await banco.SaveChangesAsync();
        (await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == comTipo)).CodigoDoProcedimento.Should().BeNull("o código não estava no horário");
        (await FinalizarNoConsultorioAsync(c, comTipo)).GuiaPendente.Should().BeNull("a guia nasceu no finalizar");
        var guias = await a.Banco().Set<Guia>().Include(g => g.Itens).OrderBy(g => g.Numero).ToListAsync();
        guias.Should().HaveCount(2);
        guias.Should().OnlyContain(g => g.Itens.Single().CodigoTuss == Ultrassom && g.Carteirinha == "OPER-0001" && g.Situacao == SituacaoDaGuia.Rascunho);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "recepcao.guia-enviada")).Should().Be(2);

        // 4. Pronta, registrada no portal: vira a conta a receber do convênio (Convênios), que aparece no filtro e é recebida.
        a.Usuario.EntrarComoGestor();
        var faturamento = a.Servico<IServicoDeGuias>();
        foreach (var g in guias) (await faturamento.MarcarProntaAsync(g.Id)).Valor!.Valor.Should().Be(120m);
        var baixa = await faturamento.BaixarAsync(new LoteDeBaixa(Hoje, [new BaixaDeGuia(guias[0].Id, "P-EX-1"), new BaixaDeGuia(guias[1].Id, "P-EX-2")]));
        baixa.Sucesso.Should().BeTrue(baixa.Mensagem);
        var contas = a.Servico<IServicoDasContasSimples>();
        var doConvenio = (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.AVencer, CategoriaId: await a.CategoriaAsync("1.03")))).Linhas.Single();
        (doConvenio.Quem, doConvenio.Valor, doConvenio.Categoria).Should().Be(("Operadora Exemplo Saúde", 240m, "1.03 Convênios"));
        (await contas.PagarAsync(doConvenio.ParcelaId, Guid.NewGuid(), formaId: await a.FormaAsync())).Sucesso.Should().BeTrue();
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber, AbaDasContas.Pagas, CategoriaId: await a.CategoriaAsync("1.03")))).Linhas.Single().Valor.Should().Be(240m);
    }

    /// <summary>
    /// A conclusão automática (o médico não finalizou, passou do prazo, com chegada) também cria a guia do convênio. Revisão da Qualidade:
    /// dois convênios com código no MESMO lote ganham guias com números diferentes (um salvamento só repetia o número e o índice único
    /// derrubava o lote inteiro, toda rodada).
    /// </summary>
    [FatoComBanco]
    public async Task Conclusao_automatica_do_convenio_cria_a_guia_e_dois_no_mesmo_lote_tem_numeros_diferentes()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.EntrarComoGestor();
        var banco = a.Banco();
        var tipo = await banco.Set<TipoDeAtendimentoDaAgenda>().SingleAsync(t => t.Id == c.TipoSemCodigo);
        tipo.Alterar(tipo.Nome, tipo.Natureza, tipo.DuracaoEmMinutos, null, Ultrassom, null, new Autor(null, "Teste"), DateTimeOffset.UtcNow);
        await banco.SaveChangesAsync();
        var ags = new[] { await ExameDeConvenioAsync(c, 11, c.TipoSemCodigo), await ExameDeConvenioAsync(c, 14, c.TipoSemCodigo) };
        var seguro = a.Servico<IServicoDoAtendimentoSeguro>();
        (await seguro.DefinirConclusaoAutomaticaAsync(c.Profissional, true, 2)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = Hoje.AddDays(1);
        var r = await seguro.ConcluirAutomaticamenteAsync();
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor.Should().Be(2);
        (await seguro.ConcluirAutomaticamenteAsync()).Valor.Should().Be(0, "a próxima rodada não tem mais nada a concluir");

        var concluidos = await a.Banco().Set<Agendamento>().Where(x => ags.Contains(x.Id)).ToListAsync();
        concluidos.Should().OnlyContain(x => x.Situacao == SituacaoDoAgendamento.Atendido && x.Guia == GuiaDoAtendimento.Enviada);
        var guias = await a.Banco().Set<Guia>().Include(g => g.Itens).ToListAsync();
        guias.Select(g => g.Numero).Should().OnlyHaveUniqueItems().And.HaveCount(2);
        guias.Should().OnlyContain(g => g.Itens.Single().CodigoTuss == Ultrassom);
    }
}
