using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Faturamento;

/// <summary>
/// v114 (defeito da produção, 05/12/2026): na junção, quando o convênio que fica não é (ou deixa de ser) operadora ANS, o horário
/// que vinha "pelo convênio" ficava com o convênio apontando para um sem ANS: o balcão recusava e a guia nunca saía. O sem ANS é
/// particular pela tabela dele. Aqui, o cenário da cliente: a assistência sem ANS é o convênio principal, quem atende é a Recepção
/// (com as permissões dela) e o paciente chega e paga depois da junção. PostgreSQL de verdade, dados fictícios.
/// </summary>
public class JuntarConveniosSemAnsNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 19);
    private static readonly DateOnly Depois = Hoje.AddDays(6);

    private static readonly string[] Gestora =
    [
        .. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDoFaturamento.Configurar, PermissoesDoFaturamento.Ver,
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda,
    ];

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Operadora, Guid Assistencia, Guid Profissional, IReadOnlyList<Guid> Pacientes);

    /// <summary>A operadora (ANS, sem preço do particular) e a assistência (sem ANS, consulta a R$ 173). O particular custa R$ 280.</summary>
    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        Gestao(a);
        var categoria = await a.CategoriaAsync("1.01");
        var convenios = a.Servico<IServicoDeConvenios>();
        var operadora = await convenios.CriarComCadastroAsync("Assistência Fictícia Beta", null, new DadosDoConvenioDeFaturamento(Guid.Empty, "654391", categoria));
        operadora.Sucesso.Should().BeTrue(operadora.Mensagem);
        var assistencia = await convenios.CriarComCadastroAsync("BETA FICTÍCIA", null, new DadosDoConvenioDeFaturamento(Guid.Empty, "", categoria, EhOperadoraAns: false));
        assistencia.Sucesso.Should().BeTrue(assistencia.Mensagem);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        var de = Hoje.AddDays(-30);
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 280m, de))).Sucesso.Should().BeTrue();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta (Beta)", 173m, de, null, null, assistencia.Valor))).Sucesso.Should().BeTrue();
        (await tabela.DefinirContasAsync(banco, banco, categoria)).Sucesso.Should().BeTrue();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Beta", "CRM", "654411", "SP", "225125"))).Valor;
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var pacientes = new List<Guid>();
        foreach (var (nome, cpf) in new[] { ("Paciente Exemplo Beta Um", "518237491"), ("Paciente Exemplo Beta Dois", "529348592"), ("Paciente Exemplo Beta Três", "631459603") })
        {
            pacientes.Add((await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente(nome, null, new DateOnly(1981, 2, 3), RecepcaoNoBancoTests.Cpf(cpf),
                SexoDoPaciente.Feminino, "(11) 90000-0091", null, null, null, false, false, false, null, null, null, null, null, null))).Valor);
        }

        return new Cenario(a, operadora.Valor, assistencia.Valor, prof, pacientes);
    }

    private static void Gestao(AmbienteComBanco a) => a.Usuario.Entrar("Renata Gestora", Gestora);

    private static void Recepcao(AmbienteComBanco a) => a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());

    private static async Task<Guid> MarcarAsync(Cenario c, int paciente, DateOnly dia, int hora, Guid? convenio)
    {
        var r = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Pacientes[paciente], c.Profissional, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, convenio));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    private static Task<Agendamento> LerAsync(AmbienteComBanco a, Guid id) => a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == id);

    private static Task<List<Titulo>> ContasAsync(AmbienteComBanco a, Guid id)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(id);
        return a.Banco().Set<Titulo>().AsNoTracking().Include(t => t.Parcelas).Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null).ToListAsync();
    }

    /// <summary>O caso da produção: a que FICA era operadora e passa a sem ANS; os preços vêm da que sai.</summary>
    [FatoComBanco]
    public async Task O_que_fica_deixa_de_ser_operadora_e_o_horario_aberto_dele_vira_particular_pela_tabela_com_a_conta_e_a_recepcao_recebe()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var aberto = await MarcarAsync(c, 0, Depois, 9, c.Operadora);
        var cancelado = await MarcarAsync(c, 1, Depois, 10, c.Operadora);
        (await a.Servico<IServicoDaAgenda>().CancelarAsync(cancelado, "Paciente desmarcou")).Sucesso.Should().BeTrue();
        (await LerAsync(a, aberto)).ConvenioId.Should().Be(c.Operadora);
        (await ContasAsync(a, aberto)).Should().BeEmpty("pelo convênio com guia não há conta no balcão");

        var r = await a.Servico<IServicoDeConvenios>().JuntarAsync(c.Assistencia, c.Operadora, ficaEhOperadoraAns: false);
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var depois = await LerAsync(a, aberto);
        (depois.ConvenioId, depois.TabelaDoConvenioId, depois.Guia).Should().Be(((Guid?)null, (Guid?)c.Operadora, GuiaDoAtendimento.NaoSeAplica),
            "sem ANS é particular pela tabela dele: nunca 'pelo convênio'");
        var conta = (await ContasAsync(a, aberto)).Should().ContainSingle("a conta prevista entra pelo preço da tabela, uma só").Subject;
        conta.ValorTotal.Should().Be(173m);
        var historico = await LerAsync(a, cancelado);
        (historico.ConvenioId, historico.TabelaDoConvenioId).Should().Be(((Guid?)c.Operadora, (Guid?)null), "o que já aconteceu guarda a forma do dia");
        (await ContasAsync(a, cancelado)).Should().BeEmpty();
        (await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(x => x.Acao == "convenio.juntado")).Resumo.Should().Contain("1 horário(s) ainda aberto(s) passam a particular pela tabela dele");

        // O dia do atendimento: a Recepção registra a chegada e recebe no balcão pelo preço da assistência.
        a.Relogio.Hoje = Depois;
        Recepcao(a);
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(aberto, new ConferenciaDaChegada("(11) 90000-0091", null, null))).Sucesso.Should().BeTrue();
        var balcao = a.Servico<IServicoDoBalcao>();
        var cobranca = await balcao.CobrancaAsync(aberto);
        (cobranca!.Impedimento, cobranca.ValorSugerido).Should().Be(((string?)null, (decimal?)173m));
        (await balcao.AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();
        var pago = await balcao.ReceberAsync(new PagamentoNoBalcao(aberto, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 173m)], false, Guid.NewGuid()));
        pago.Sucesso.Should().BeTrue(pago.Mensagem);
        var paga = (await ContasAsync(a, aberto)).Should().ContainSingle().Subject;
        (paga.ValorTotal, paga.Parcelas.Sum(p => p.ValorBaixado)).Should().Be((173m, 173m));
    }

    /// <summary>A que SAI é a operadora; a que fica já é a assistência sem ANS e continua assim.</summary>
    [FatoComBanco]
    public async Task O_que_sai_e_operadora_e_o_horario_aberto_dele_vira_particular_pela_tabela_do_que_fica()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var aberto = await MarcarAsync(c, 0, Depois, 9, c.Operadora);
        var pelaTabela = await MarcarAsync(c, 1, Depois, 10, c.Assistencia);

        var r = await a.Servico<IServicoDeConvenios>().JuntarAsync(c.Operadora, c.Assistencia, ficaEhOperadoraAns: false);
        r.Sucesso.Should().BeTrue(r.Mensagem);

        foreach (var id in new[] { aberto, pelaTabela })
        {
            var x = await LerAsync(a, id);
            (x.ConvenioId, x.TabelaDoConvenioId).Should().Be(((Guid?)null, (Guid?)c.Assistencia));
            (await ContasAsync(a, id)).Should().ContainSingle().Which.ValorTotal.Should().Be(173m);
        }

        (await a.Banco().Set<Agendamento>().CountAsync(x => x.ConvenioId == c.Assistencia || x.ConvenioId == c.Operadora)).Should().Be(0, "nenhum horário preso num sem ANS");
    }

    /// <summary>O contrário: a que fica é (e continua) operadora; o horário aberto pela tabela da assistência passa a ir pela guia.</summary>
    [FatoComBanco]
    public async Task O_que_fica_e_operadora_e_o_horario_aberto_pela_tabela_passa_a_ir_pela_guia_e_a_conta_prevista_sai()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var aberto = await MarcarAsync(c, 0, Depois, 9, c.Assistencia);
        (await ContasAsync(a, aberto)).Should().ContainSingle().Which.ValorTotal.Should().Be(173m);

        var r = await a.Servico<IServicoDeConvenios>().JuntarAsync(c.Assistencia, c.Operadora, ficaEhOperadoraAns: true);
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var depois = await LerAsync(a, aberto);
        (depois.ConvenioId, depois.TabelaDoConvenioId).Should().Be(((Guid?)c.Operadora, (Guid?)null));
        (await ContasAsync(a, aberto)).Should().BeEmpty("pelo convênio com guia, a conta prevista do particular sai");
        (await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(x => x.Acao == "convenio.juntado")).Resumo.Should().Contain("1 horário(s) ainda aberto(s) passam a ir pela guia");
    }

    /// <summary>Paciente que já chegou pelo convênio que deixa de ser operadora: a junção espera, e nada muda.</summary>
    [FatoComBanco]
    public async Task Com_paciente_que_ja_chegou_pelo_convenio_que_deixa_de_ser_operadora_a_juncao_e_recusada_e_nada_muda()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var chegou = await MarcarAsync(c, 0, Hoje, 15, c.Operadora);
        Recepcao(a);
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(chegou, new ConferenciaDaChegada("(11) 90000-0091", null, null))).Sucesso.Should().BeTrue();
        Gestao(a);

        var r = await a.Servico<IServicoDeConvenios>().JuntarAsync(c.Assistencia, c.Operadora, ficaEhOperadoraAns: false);

        (r.Sucesso, r.Campo).Should().Be((false, "ficaEhOperadoraAns"));
        r.Mensagem.Should().Contain("1 paciente(s)").And.Contain("Recepção do dia").And.Contain("Corrigir atendimento").And.Contain("(dia ");
        (await LerAsync(a, chegou)).ConvenioId.Should().Be(c.Operadora);
        var assistencia = await a.Banco().Set<ConvenioDeFaturamento>().SingleAsync(x => x.Id == c.Assistencia);
        assistencia.Situacao.Should().Be(SituacaoDoConvenio.Ativo, "tudo ou nada");
        (await a.Banco().Set<ConvenioDeFaturamento>().SingleAsync(x => x.Id == c.Operadora)).EhOperadoraAns.Should().BeTrue();
        (await a.Banco().Set<PrecoDoParticular>().CountAsync(p => p.ConvenioId == c.Assistencia)).Should().Be(1);
    }

    /// <summary>Guia pela metade no convênio que deixa de ser operadora: a mesma trava da edição do convênio vale na junção.</summary>
    [FatoComBanco]
    public async Task Com_guia_ainda_nao_registrada_no_convenio_que_deixa_de_ser_operadora_a_juncao_e_recusada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var guia = Guia.Criar(1, new DadosDaGuia(TipoDeGuia.Consulta, c.Operadora, c.Pacientes[0], "Paciente Exemplo Beta Um", "0000000000011", null, Hoje,
            new ProfissionalDaGuia("Dra. Exemplo Beta", "CRM", "654411", "SP", "225125"), null, null, [("10101012", null, 1)], null, TipoDeConsulta.Primeira, null),
            new Autor(Guid.NewGuid(), "Renata Gestora"), a.Relogio.Agora);
        var banco = a.Banco();
        banco.Add(guia);
        await banco.SaveChangesAsync();

        var r = await a.Servico<IServicoDeConvenios>().JuntarAsync(c.Assistencia, c.Operadora, ficaEhOperadoraAns: false);

        (r.Sucesso, r.Campo).Should().Be((false, "ficaEhOperadoraAns"));
        r.Mensagem.Should().Contain("1 guia(s)").And.Contain("Termine ou cancele");
        (await a.Banco().Set<ConvenioDeFaturamento>().AsNoTracking().SingleAsync(x => x.Id == c.Operadora)).EhOperadoraAns.Should().BeTrue();
    }

    /// <summary>O contrário também espera: quem já chegou como particular pela tabela não vira "pelo convênio" no meio do atendimento.</summary>
    [FatoComBanco]
    public async Task Com_paciente_que_ja_chegou_pela_tabela_do_que_passa_a_operadora_a_juncao_e_recusada_e_a_conta_fica()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var chegou = await MarcarAsync(c, 0, Hoje, 15, c.Assistencia);
        Recepcao(a);
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(chegou, new ConferenciaDaChegada("(11) 90000-0091", null, null))).Sucesso.Should().BeTrue();
        Gestao(a);

        var r = await a.Servico<IServicoDeConvenios>().JuntarAsync(c.Assistencia, c.Operadora, ficaEhOperadoraAns: true);

        (r.Sucesso, r.Campo).Should().Be((false, "ficaEhOperadoraAns"));
        r.Mensagem.Should().Contain("1 paciente(s)").And.Contain("Corrigir atendimento").And.Contain("(dia ");
        var depois = await LerAsync(a, chegou);
        (depois.ConvenioId, depois.TabelaDoConvenioId).Should().Be(((Guid?)null, (Guid?)c.Assistencia));
        (await ContasAsync(a, chegou)).Should().ContainSingle().Which.ValorTotal.Should().Be(173m);
    }

    /// <summary>
    /// Sem ANS com sem ANS (o caso mais comum da cliente): a paciente chegou, a conta teve ajuste manual e a Recepção já recebeu.
    /// A junção só troca o nome da tabela: a conta, o ajuste e o recebimento ficam como estão, sem lançamento novo.
    /// </summary>
    [FatoComBanco]
    public async Task Sem_ANS_com_sem_ANS_o_atendimento_pago_com_ajuste_manual_so_muda_de_tabela_e_o_dinheiro_fica_como_esta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var gama = await a.Servico<IServicoDeConvenios>().CriarComCadastroAsync("Assistência Fictícia Gama", null,
            new DadosDoConvenioDeFaturamento(Guid.Empty, "", await a.CategoriaAsync("1.01"), EhOperadoraAns: false));
        gama.Sucesso.Should().BeTrue(gama.Mensagem);
        var pago = await MarcarAsync(c, 0, Hoje, 15, c.Assistencia);
        Recepcao(a);
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(pago, new ConferenciaDaChegada("(11) 90000-0091", null, null))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Renata Gestora", [.. Gestora, PermissoesDaRecepcao.AjustarValorDoAtendimento, PermissoesDaRecepcao.DarDesconto]);
        var ajuste = await a.Servico<IServicoDaTrocaDeAtendimento>().AjustarValorAsync(pago, 150m, MotivoDoAjusteDeValor.Desconto, "Combinado com a paciente");
        ajuste.Sucesso.Should().BeTrue(ajuste.Mensagem);
        Recepcao(a);
        var balcao = a.Servico<IServicoDoBalcao>();
        (await balcao.AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();
        var recebido = await balcao.ReceberAsync(new PagamentoNoBalcao(pago, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 150m)], false, Guid.NewGuid()));
        recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
        var movimentos = await a.Banco().Set<Movimento>().CountAsync();
        var titulos = await a.Banco().Set<Titulo>().CountAsync();
        var ajustes = await a.Banco().Set<AjusteDeValorDoTitulo>().CountAsync();
        Gestao(a);

        var r = await a.Servico<IServicoDeConvenios>().JuntarAsync(c.Assistencia, gama.Valor, ficaEhOperadoraAns: false);
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var depois = await LerAsync(a, pago);
        (depois.ConvenioId, depois.TabelaDoConvenioId, depois.Situacao).Should().Be(((Guid?)null, (Guid?)gama.Valor, SituacaoDoAgendamento.Chegou));
        var conta = (await ContasAsync(a, pago)).Should().ContainSingle().Subject;
        (conta.ValorTotal, conta.Parcelas.Sum(p => p.ValorBaixado)).Should().Be((150m, 150m), "o ajuste manual e o recebimento não mudam com a junção");
        (await a.Banco().Set<Movimento>().CountAsync()).Should().Be(movimentos);
        (await a.Banco().Set<Titulo>().CountAsync()).Should().Be(titulos);
        (await a.Banco().Set<AjusteDeValorDoTitulo>().CountAsync()).Should().Be(ajustes);
    }

    /// <summary>Revisão da Qualidade: o horário marcado e já pago como particular não vira "pelo convênio" (a guia cobraria de novo).</summary>
    [FatoComBanco]
    public async Task Com_horario_marcado_ja_pago_pela_tabela_do_que_passa_a_operadora_a_juncao_e_recusada_e_a_conta_paga_fica()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var adiantado = await MarcarAsync(c, 0, Depois, 9, c.Assistencia);
        Recepcao(a);
        var balcao = a.Servico<IServicoDoBalcao>();
        (await balcao.AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();
        var pago = await balcao.ReceberAsync(new PagamentoNoBalcao(adiantado, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 173m)], false, Guid.NewGuid()));
        pago.Sucesso.Should().BeTrue(pago.Mensagem);
        Gestao(a);

        var r = await a.Servico<IServicoDeConvenios>().JuntarAsync(c.Assistencia, c.Operadora, ficaEhOperadoraAns: true);

        (r.Sucesso, r.Campo).Should().Be((false, "ficaEhOperadoraAns"));
        r.Mensagem.Should().Contain("1 horário(s)").And.Contain("Devolva o recebimento").And.Contain("(dia ");
        var depois = await LerAsync(a, adiantado);
        (depois.ConvenioId, depois.TabelaDoConvenioId, depois.Situacao).Should().Be(((Guid?)null, (Guid?)c.Assistencia, SituacaoDoAgendamento.Agendado));
        var conta = (await ContasAsync(a, adiantado)).Should().ContainSingle().Subject;
        (conta.ValorTotal, conta.Parcelas.Sum(p => p.ValorBaixado)).Should().Be((173m, 173m));
    }

    /// <summary>Revisão da Qualidade: atendido com guia pendente não fica preso num convênio que deixa de ser operadora.</summary>
    [FatoComBanco]
    public async Task Com_atendido_de_guia_pendente_no_convenio_que_deixa_de_ser_operadora_a_juncao_e_recusada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var atendido = await MarcarAsync(c, 0, Hoje, 15, c.Operadora);
        // O estado que a produção guarda quando o código do procedimento falta: atendido, pelo convênio, com a guia pendente.
        await a.Banco().Set<Agendamento>().Where(x => x.Id == atendido)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Situacao, SituacaoDoAgendamento.Atendido).SetProperty(x => x.Guia, GuiaDoAtendimento.Pendente));

        var r = await a.Servico<IServicoDeConvenios>().JuntarAsync(c.Assistencia, c.Operadora, ficaEhOperadoraAns: false);

        (r.Sucesso, r.Campo).Should().Be((false, "ficaEhOperadoraAns"));
        r.Mensagem.Should().Contain("1 atendimento(s) com guia pendente").And.Contain("Sem guia").And.Contain($"dia {Hoje:dd/MM/yyyy}");
        var previa = await a.Servico<IServicoDeConvenios>().PreverJuncaoAsync(c.Assistencia, c.Operadora);
        previa.ImpedimentosSeNaoOperadora.Should().ContainSingle().Which.Should().Contain("1 atendimento(s) com guia pendente", "a prévia mostra antes o que a gravação recusa");
        previa.ImpedimentosSeOperadora.Should().BeEmpty();
        (await LerAsync(a, atendido)).ConvenioId.Should().Be(c.Operadora);
    }

    /// <summary>Revisão da Qualidade: quem ficou em "chegou" num dia passado também segura a junção (não fica pelo convênio de um sem ANS).</summary>
    [FatoComBanco]
    public async Task Com_paciente_que_ficou_em_chegou_num_dia_passado_a_juncao_tambem_e_recusada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var esquecido = await MarcarAsync(c, 0, Hoje, 15, c.Operadora);
        Recepcao(a);
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(esquecido, new ConferenciaDaChegada("(11) 90000-0091", null, null))).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = Hoje.AddDays(5);
        Gestao(a);

        var r = await a.Servico<IServicoDeConvenios>().JuntarAsync(c.Assistencia, c.Operadora, ficaEhOperadoraAns: false);

        (r.Sucesso, r.Campo).Should().Be((false, "ficaEhOperadoraAns"));
        r.Mensagem.Should().Contain("1 paciente(s)").And.Contain("Corrigir atendimento").And.Contain("(dia ");
    }

    /// <summary>Tudo ou nada: a segunda gravação (as contas) falha e a junção inteira volta, sem nada pela metade.</summary>
    [FatoComBanco]
    public async Task Quando_a_gravacao_das_contas_falha_a_juncao_inteira_volta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var aberto = await MarcarAsync(c, 0, Depois, 9, c.Operadora);
        // A falha plantada: o banco recusa qualquer conta nova (só neste banco de teste).
        await a.Banco().Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION cdml.recusa_de_teste() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'falha plantada pelo teste'; END $$;
            CREATE TRIGGER recusa_de_teste BEFORE INSERT ON cdml."Titulos" FOR EACH ROW EXECUTE FUNCTION cdml.recusa_de_teste();
            """);

        var juntar = async () => await a.Servico<IServicoDeConvenios>().JuntarAsync(c.Assistencia, c.Operadora, ficaEhOperadoraAns: false);
        await juntar.Should().ThrowAsync<Exception>();

        var banco = a.Banco(); // escopo novo: lê o que ficou no banco
        var horario = await banco.Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == aberto);
        (horario.ConvenioId, horario.TabelaDoConvenioId).Should().Be(((Guid?)c.Operadora, (Guid?)null), "a primeira gravação voltou junto");
        var convenios = await banco.Set<ConvenioDeFaturamento>().AsNoTracking().ToListAsync();
        convenios.Single(x => x.Id == c.Assistencia).Situacao.Should().Be(SituacaoDoConvenio.Ativo);
        convenios.Single(x => x.Id == c.Operadora).EhOperadoraAns.Should().BeTrue();
        (await banco.Set<PrecoDoParticular>().AsNoTracking().CountAsync(p => p.ConvenioId == c.Assistencia)).Should().Be(1);
        (await banco.Set<RegistroDeAuditoria>().AsNoTracking().CountAsync(x => x.Acao == "convenio.juntado")).Should().Be(0);
    }
}
