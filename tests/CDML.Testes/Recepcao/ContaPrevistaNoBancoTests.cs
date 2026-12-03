using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// A conta a receber prevista desde a marcação (dono, 20/11/2026), sobre um PostgreSQL de verdade e dados fictícios. Hoje é
/// quinta, 12/11/2026. Um título só por atendimento (ChaveDoAtendimento): o mesmo que o balcão recebe; cancelar ou faltar cancela
/// a conta com o motivo; remarcar muda o vencimento; pacote que cobre não gera conta.
/// </summary>
public class ContaPrevistaNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Paciente);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Prevista", "CRM", "654399", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 280m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await tabela.DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();

        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Prevista", null, new DateOnly(1981, 4, 2),
            RecepcaoNoBancoTests.Cpf("518237461"), SexoDoPaciente.Feminino, "(11) 90000-0002", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        return new Cenario(a, prof, paciente);
    }

    private static async Task<Guid> MarcarAsync(Cenario c, DateOnly dia, int hora)
    {
        var r = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    private static Task<List<Titulo>> TitulosAsync(AmbienteComBanco a, Guid agendamento)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(agendamento);
        return a.Banco().Set<Titulo>().Include(t => t.Parcelas).Where(t => t.ChaveDeOrigem != null && t.ChaveDeOrigem.StartsWith(chave)).ToListAsync();
    }

    [FatoComBanco]
    public async Task Preco_por_tipo_de_atendimento_a_conta_prevista_sai_com_o_preco_certo_e_a_especialidade_nao_entra()
    {
        // v95 (dono: "sem especialidades"): o preço é o do tipo de atendimento; sem tipo, o geral. A especialidade da profissional
        // (Clínica geral, do cenário) não muda nada, nem quando a tabela ainda manda uma.
        var c = await CenarioAsync();
        await using var a = c.A;
        var gestora = new Autor(null, "Renata Gestora");
        var consultaDaAgenda = TipoDeAtendimentoDaAgenda.Criar("Consulta clínica (teste)", TipoDeAgendamento.Consulta, 30, null, null, null, gestora, DateTimeOffset.UnixEpoch);
        var retornoDaAgenda = TipoDeAtendimentoDaAgenda.Criar("Retorno clínico (teste)", TipoDeAgendamento.Consulta, 30, null, null, null, gestora, DateTimeOffset.UnixEpoch);
        var banco = a.Banco();
        banco.AddRange(consultaDaAgenda, retornoDaAgenda);
        await banco.SaveChangesAsync();

        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        foreach (var (valor, especialidade, tipo) in new (decimal, string?, Guid?)[] { (250m, "Clínica geral", consultaDaAgenda.Id), (0m, null, retornoDaAgenda.Id) })
        {
            var r = await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", valor, new DateOnly(2026, 1, 1), especialidade, tipo));
            r.Sucesso.Should().BeTrue(r.Mensagem);
        }

        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 100m, new DateOnly(2026, 1, 1), null, Guid.NewGuid())))
            .Campo.Should().Be("tipoDeAtendimento");
        var lida = await tabela.LerAsync();
        lida.TiposDeAtendimento.Select(t => t.Rotulo).Should().Contain(["Consulta clínica (teste)", "Retorno clínico (teste)"]);
        lida.Precos.Should().ContainSingle(p => p.Valor == 250m).Which.Should().Match<PrecoNaTabela>(p => p.Especialidade == null && p.TipoDeAtendimento == "Consulta clínica (teste)");
        lida.Precos.Count(p => p.Vigente).Should().Be(3, "o geral de antes segue; cada tipo tem o seu preço");

        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        async Task<decimal?> PrevistaAsync(DateOnly dia, int hora, Guid? tipoDaAgenda)
        {
            var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null,
                TipoDeAtendimentoId: tipoDaAgenda));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return (await TitulosAsync(a, r.Valor!.AgendamentoId)).SingleOrDefault()?.Parcelas.Single().Valor;
        }

        (await PrevistaAsync(Hoje.AddDays(4), 9, consultaDaAgenda.Id)).Should().Be(250m, "o preço do tipo");
        (await PrevistaAsync(Hoje.AddDays(4), 10, null)).Should().Be(280m, "sem tipo: o geral (a especialidade da profissional não entra)");
        (await PrevistaAsync(Hoje.AddDays(4), 11, retornoDaAgenda.Id)).Should().BeNull("retorno a R$ 0: o preço existe, e não nasce conta de zero");
    }

    [FatoComBanco]
    public async Task Preco_de_exame_ligado_ao_exame_o_Agendar_e_a_cobranca_acham_o_preco_do_exame()
    {
        // v90 (dono): com o tipo Exame, o preço escolhe um exame do cadastro (tipo de atendimento de natureza Exame) e fica ligado a ele.
        var c = await CenarioAsync();
        await using var a = c.A;
        var gestora = new Autor(null, "Renata Gestora");
        var ultrassom = TipoDeAtendimentoDaAgenda.Criar("Ultrassom fictício", TipoDeAgendamento.Exame, 30, null, null, null, gestora, DateTimeOffset.UnixEpoch);
        var eletro = TipoDeAtendimentoDaAgenda.Criar("Eletro fictício", TipoDeAgendamento.Exame, 30, null, null, null, gestora, DateTimeOffset.UnixEpoch);
        var consultaDaAgenda = TipoDeAtendimentoDaAgenda.Criar("Consulta fictícia da agenda", TipoDeAgendamento.Consulta, 30, null, null, null, gestora, DateTimeOffset.UnixEpoch);
        var banco = a.Banco();
        banco.AddRange(ultrassom, eletro, consultaDaAgenda);
        await banco.SaveChangesAsync();

        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Exame, null, null, "Ultrassom fictício", 190m, new DateOnly(2026, 1, 1), null, ultrassom.Id)))
            .Sucesso.Should().BeTrue();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Exame, null, null, "Exame", 60m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        // A regra mora no serviço: especialidade não entra em exame; exame não entra em consulta; preço de exame não se liga a um tipo de consulta.
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "x", 1m, new DateOnly(2026, 1, 1), null, ultrassom.Id)))
            .Campo.Should().Be("tipoDeAtendimento");
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Exame, null, null, "x", 1m, new DateOnly(2026, 1, 1), null, consultaDaAgenda.Id)))
            .Campo.Should().Be("tipoDeAtendimento");

        var lida = await tabela.LerAsync();
        lida.Exames.Select(e => e.Rotulo).Should().Contain(["Ultrassom fictício", "Eletro fictício"]).And.NotContain("Consulta fictícia da agenda");
        lida.Especialidades.Should().NotContain(["Ultrassom fictício", "Eletro fictício"]);
        lida.Precos.Single(p => p.Valor == 190m).Should().Match<PrecoNaTabela>(p => p.Tipo == TipoDeAgendamento.Exame && p.TipoDeAtendimentoId == ultrassom.Id
            && p.TipoDeAtendimento == "Ultrassom fictício" && p.Especialidade == null);

        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var dia = Hoje.AddDays(4);
        // O Agendar: o preço previsto que ele mostra ao escolher o exame.
        var agenda = a.Servico<IConsultasDaAgenda>();
        (await agenda.PrecoPrevistoAsync(c.Profissional, TipoDeAgendamento.Exame, ultrassom.Id, dia)).Should().Be(190m, "o preço do ultrassom");
        (await agenda.PrecoPrevistoAsync(c.Profissional, TipoDeAgendamento.Exame, eletro.Id, dia)).Should().Be(60m, "outro exame cai no preço geral de exame");

        // A cobrança: a conta prevista da marcação e o valor que o balcão sugere.
        var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(9, 0), TipoDeAgendamento.Exame, null,
            TipoDeAtendimentoId: ultrassom.Id));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var id = r.Valor!.AgendamentoId;
        (await TitulosAsync(a, id)).Should().ContainSingle().Which.Parcelas.Single().Valor.Should().Be(190m);
        a.Relogio.Hoje = dia;
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(id))!.ValorSugerido.Should().Be(190m);
    }

    [FatoComBanco]
    public async Task Preco_por_sessao_o_Agendar_a_conta_prevista_e_o_balcao_usam_o_preco_do_procedimento()
    {
        // v91 (dono): o tipo Sessão; o preço escolhe um procedimento ou sessão do cadastro (tipo de atendimento de natureza Sessão).
        var c = await CenarioAsync();
        await using var a = c.A;
        var gestora = new Autor(null, "Renata Gestora");
        var infiltracao = TipoDeAtendimentoDaAgenda.Criar("Infiltração fictícia", TipoDeAgendamento.Sessao, 40, null, null, null, gestora, DateTimeOffset.UnixEpoch);
        var peeling = TipoDeAtendimentoDaAgenda.Criar("Peeling fictício", TipoDeAgendamento.Sessao, 30, null, null, null, gestora, DateTimeOffset.UnixEpoch);
        var exame = TipoDeAtendimentoDaAgenda.Criar("Exame fictício", TipoDeAgendamento.Exame, 30, null, null, null, gestora, DateTimeOffset.UnixEpoch);
        var consultaDaAgenda = TipoDeAtendimentoDaAgenda.Criar("Consulta fictícia da agenda", TipoDeAgendamento.Consulta, 30, null, null, null, gestora, DateTimeOffset.UnixEpoch);
        var banco = a.Banco();
        banco.AddRange(infiltracao, peeling, exame, consultaDaAgenda);
        await banco.SaveChangesAsync();

        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Sessao, null, null, "Infiltração fictícia", 263m, new DateOnly(2026, 1, 1), null, infiltracao.Id)))
            .Sucesso.Should().BeTrue();
        // A regra mora no serviço: exame não entra no tipo Sessão; sessão não entra em consulta. (v95: especialidade não existe mais.)
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Sessao, null, null, "x", 1m, new DateOnly(2026, 1, 1), null, exame.Id)))
            .Campo.Should().Be("tipoDeAtendimento");
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Sessao, null, null, "x", 1m, new DateOnly(2026, 1, 1), null, consultaDaAgenda.Id)))
            .Campo.Should().Be("tipoDeAtendimento", "o preço de sessão só se liga a um procedimento ou sessão do cadastro");
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "x", 1m, new DateOnly(2026, 1, 1), null, infiltracao.Id)))
            .Campo.Should().Be("tipoDeAtendimento");
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Exame, null, null, "x", 1m, new DateOnly(2026, 1, 1), null, peeling.Id)))
            .Campo.Should().Be("tipoDeAtendimento");

        var lida = await tabela.LerAsync();
        lida.Sessoes.Select(e => e.Rotulo).Should().BeEquivalentTo(["Infiltração fictícia", "Peeling fictício"]);
        lida.Exames.Select(e => e.Rotulo).Should().NotContain(["Infiltração fictícia", "Peeling fictício"]);
        lida.Precos.Single(p => p.Valor == 263m).Should().Match<PrecoNaTabela>(p => p.Tipo == TipoDeAgendamento.Sessao && p.TipoDeAtendimentoId == infiltracao.Id
            && p.TipoDeAtendimento == "Infiltração fictícia");

        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var dia = Hoje.AddDays(4);
        var agenda = a.Servico<IConsultasDaAgenda>();
        (await agenda.PrecoPrevistoAsync(c.Profissional, TipoDeAgendamento.Sessao, infiltracao.Id, dia)).Should().Be(263m, "o Agendar mostra o preço da sessão");
        (await agenda.PrecoPrevistoAsync(c.Profissional, TipoDeAgendamento.Sessao, peeling.Id, dia)).Should().BeNull("o peeling não tem preço: a recepção não inventa um");

        // A marcação com o procedimento: a duração dele, a conta prevista com o preço e a descrição dele (a do recibo), e o balcão.
        var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(9, 0), TipoDeAgendamento.Sessao, null,
            TipoDeAtendimentoId: infiltracao.Id));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var id = r.Valor!.AgendamentoId;
        var marcado = await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == id);
        (marcado.Tipo, marcado.DuracaoEmMinutos).Should().Be((TipoDeAgendamento.Sessao, 40));
        var conta = (await TitulosAsync(a, id)).Should().ContainSingle().Subject;
        conta.Parcelas.Single().Valor.Should().Be(263m);
        conta.Descricao.Should().StartWith("Infiltração fictícia", "a conta e o recibo dizem o procedimento");
        a.Relogio.Hoje = dia;
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(id))!.ValorSugerido.Should().Be(263m);
    }

    [FatoComBanco]
    public async Task Convenio_com_preco_por_tipo_de_atendimento_o_Agendar_traz_o_preco_do_convenio_e_o_particular_nao_muda()
    {
        // v91 (dono): o convênio (como o BRASEG) com preço de consulta, de exame e de sessão, sem código TUSS. v95: pelo tipo de atendimento.
        var c = await CenarioAsync();
        await using var a = c.A;
        var gestora = new Autor(null, "Renata Gestora");
        var exame = TipoDeAtendimentoDaAgenda.Criar("USG fictício", TipoDeAgendamento.Exame, 30, null, null, null, gestora, DateTimeOffset.UnixEpoch);
        var sessao = TipoDeAtendimentoDaAgenda.Criar("Aplicação fictícia", TipoDeAgendamento.Sessao, 30, null, null, null, gestora, DateTimeOffset.UnixEpoch);
        var consulta = TipoDeAtendimentoDaAgenda.Criar("Consulta clínica fictícia", TipoDeAgendamento.Consulta, 30, null, null, null, gestora, DateTimeOffset.UnixEpoch);
        var banco = a.Banco();
        banco.AddRange(exame, sessao, consulta);
        await banco.SaveChangesAsync();

        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDoFaturamento.Configurar]);
        var convenios = a.Servico<IServicoDeConvenios>();
        var categoria = await a.CategoriaAsync("1.01");
        var conv = await convenios.CriarComCadastroAsync("Convênio Fictício Sul", null, new DadosDoConvenioDeFaturamento(Guid.Empty, "654321", categoria));
        conv.Sucesso.Should().BeTrue(conv.Mensagem);
        var outro = await convenios.CriarComCadastroAsync("Convênio Fictício Sem Tabela", null, new DadosDoConvenioDeFaturamento(Guid.Empty, "654322", categoria));
        outro.Sucesso.Should().BeTrue(outro.Mensagem);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        var de = new DateOnly(2026, 1, 1);
        foreach (var p in new[]
                 {
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta clínica fictícia", 132m, de, null, consulta.Id, conv.Valor),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Exame, null, null, "USG fictício", 97m, de, null, exame.Id, conv.Valor),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Sessao, null, null, "Aplicação fictícia", 207m, de, null, sessao.Id, conv.Valor),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Sessao, null, null, "Aplicação fictícia", 288m, de, null, sessao.Id),
                 })
        {
            (await tabela.IncluirPrecoAsync(p)).Sucesso.Should().BeTrue();
        }

        // O preço do convênio na mesma chave do particular não fecha o do particular (cada tabela é uma).
        var particular = await tabela.LerAsync();
        particular.Precos.Select(p => p.Valor).Should().BeEquivalentTo([280m, 288m], "a consulta do cenário e a sessão: nenhum preço do convênio");
        particular.Precos.Should().OnlyContain(p => p.Vigente);
        particular.Convenios.Select(x => x.Rotulo).Should().Contain(["Convênio Fictício Sul", "Convênio Fictício Sem Tabela"]);
        var doConvenio = await tabela.LerAsync(conv.Valor);
        doConvenio.ConvenioId.Should().Be(conv.Valor);
        doConvenio.Precos.Select(p => p.Valor).Should().BeEquivalentTo([132m, 97m, 207m]);
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "x", 1m, de, null, null, Guid.NewGuid()))).Campo.Should().Be("convenio");

        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var dia = Hoje.AddDays(4);
        var agenda = a.Servico<IConsultasDaAgenda>();
        (await agenda.PrecoPrevistoAsync(c.Profissional, TipoDeAgendamento.Consulta, consulta.Id, dia, conv.Valor)).Should().Be(132m, "a consulta pelo tipo, na tabela do convênio");
        (await agenda.PrecoPrevistoAsync(c.Profissional, TipoDeAgendamento.Consulta, null, dia, conv.Valor)).Should().BeNull("sem tipo, o convênio não tem preço geral de consulta");
        (await agenda.PrecoPrevistoAsync(c.Profissional, TipoDeAgendamento.Exame, exame.Id, dia, conv.Valor)).Should().Be(97m);
        (await agenda.PrecoPrevistoAsync(c.Profissional, TipoDeAgendamento.Sessao, sessao.Id, dia, conv.Valor)).Should().Be(207m);
        (await agenda.PrecoPrevistoAsync(c.Profissional, TipoDeAgendamento.Consulta, null, dia, outro.Valor)).Should().BeNull("o outro convênio não tem tabela");
        (await agenda.PrecoPrevistoAsync(c.Profissional, TipoDeAgendamento.Consulta, null, dia)).Should().Be(280m, "o particular continua com o preço dele");
        (await agenda.PrecoPrevistoAsync(c.Profissional, TipoDeAgendamento.Sessao, sessao.Id, dia)).Should().Be(288m);

        // A marcação particular não pega o preço do convênio (a conta prevista e o balcão).
        var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(9, 0), TipoDeAgendamento.Sessao, null,
            TipoDeAtendimentoId: sessao.Id));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await TitulosAsync(a, r.Valor!.AgendamentoId)).Should().ContainSingle().Which.Parcelas.Single().Valor.Should().Be(288m);
    }

    [FatoComBanco]
    public async Task Marcar_sem_pagar_lanca_a_conta_prevista_e_o_balcao_recebe_a_mesma_conta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var dia = Hoje.AddDays(6);
        var id = await MarcarAsync(c, dia, 9);

        var prevista = (await TitulosAsync(a, id)).Should().ContainSingle().Subject;
        (prevista.Origem, prevista.ContraparteId, prevista.Cancelado, prevista.Competencia.Month).Should().Be((OrigemDoTitulo.Atendimento, c.Paciente, false, dia.Month));
        prevista.Parcelas.Single().Should().Match<Parcela>(p => p.Valor == 280m && p.Saldo == 280m && p.Vencimento == dia);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "titulo.lancado" && x.EntidadeId == prevista.Id)).Should().Be(1);

        // O selo da agenda e da fila: "A receber R$ 280,00" antes e depois de chegar sem pagar (depois, em atenção; dono, 26/11/2026).
        a.Relogio.Hoje = dia;
        string Selo() => CDML.Web.Telas.Recepcao.RotulosDaRecepcao.Pagamento(
            a.Servico<IConsultasDaRecepcao>().FilaAsync(dia).GetAwaiter().GetResult().Itens.Single(x => x.AgendamentoId == id))!.Value.Texto;
        Selo().Should().Be($"A receber {CDML.Web.Design.Formato.Dinheiro(280m)}");
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(id, new ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
        Selo().Should().Be($"A receber {CDML.Web.Design.Formato.Dinheiro(280m)}", "chegou sem pagar: o alerta de cobrar do dia (o médico atende do mesmo jeito)");

        // O balcão recebe a MESMA conta: nada de segunda conta.
        var balcao = a.Servico<IServicoDoBalcao>();
        (await balcao.AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();
        (await balcao.CobrancaAsync(id))!.ValorSugerido.Should().Be(280m);
        var r = await balcao.ReceberAsync(new PagamentoNoBalcao(id, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 280m)], false, Guid.NewGuid()));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var depois = (await TitulosAsync(a, id)).Should().ContainSingle().Subject;
        (depois.Id, depois.Parcelas.Single().Saldo).Should().Be((prevista.Id, 0m));
        Selo().Should().Be("Pago · Dinheiro");
    }

    [FatoComBanco]
    public async Task Pago_ao_marcar_a_conta_nasce_e_ja_fica_quitada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        (await balcao.AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();
        var id = await MarcarAsync(c, Hoje.AddDays(4), 10); // segunda, 16/11
        (await balcao.ReceberAsync(new PagamentoNoBalcao(id, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 280m)], false, Guid.NewGuid()))).Sucesso.Should().BeTrue();
        (await TitulosAsync(a, id)).Should().ContainSingle().Which.Parcelas.Single().Saldo.Should().Be(0m);
    }

    [FatoComBanco]
    public async Task Cancelar_ou_faltar_cancela_a_conta_com_o_motivo_e_a_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var cancelado = await MarcarAsync(c, Hoje.AddDays(6), 9); // quarta, 18/11
        a.Relogio.Hoje = Hoje.AddDays(-1); // marcado na véspera para hoje às 8h; o relógio do teste marca 10h
        var faltou = await MarcarAsync(c, Hoje, 8);
        a.Relogio.Hoje = Hoje;

        (await a.Servico<IServicoDaAgenda>().CancelarAsync(cancelado, "Paciente viajou")).Sucesso.Should().BeTrue();
        var t1 = (await TitulosAsync(a, cancelado)).Should().ContainSingle().Subject;
        (t1.Cancelado, t1.MotivoDoCancelamento, t1.CanceladoPorNome).Should().Be((true, "Consulta cancelada: Paciente viajou", "Joana Recepção"));

        (await a.Servico<IServicoDoAtendimento>().RegistrarFaltaAsync(faltou)).Sucesso.Should().BeTrue();
        var t2 = (await TitulosAsync(a, faltou)).Should().ContainSingle().Subject;
        (t2.Cancelado, t2.MotivoDoCancelamento).Should().Be((true, ContaDoAgendamento.MotivoDaFalta));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "titulo.cancelado" && (x.EntidadeId == t1.Id || x.EntidadeId == t2.Id))).Should().Be(2);

        // Nada some: o título cancelado continua no banco, com quem, quando e por quê.
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(cancelado))!.Impedimento.Should().NotBeNull("horário cancelado não se cobra");
    }

    /// <summary>
    /// v110 (dono, 03/12/2026): o paciente chegou depois da falta. Desfeita, a conta prevista volta no mesmo salvar (uma só: desfazer
    /// duas vezes não duplica); a cancelada à mão não volta (v104); o CRM ganha a nota; a trilha guarda quem, quando e o motivo; o
    /// horário já ocupado por um encaixe deixa desfazer, com o aviso; dia passado não desfaz.
    /// </summary>
    [FatoComBanco]
    public async Task V110_desfazer_a_falta_traz_a_conta_prevista_uma_vez_e_a_cancelada_a_mao_nao_volta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Relogio.Hoje = Hoje.AddDays(-1); // marcados na véspera para hoje; o relógio do teste marca 10h
        var faltou = await MarcarAsync(c, Hoje, 8);
        var aMao = await MarcarAsync(c, Hoje, 9);
        a.Relogio.Hoje = Hoje;
        var atendimento = a.Servico<IServicoDoAtendimento>();

        (await atendimento.RegistrarFaltaAsync(faltou)).Sucesso.Should().BeTrue();
        (await TitulosAsync(a, faltou)).Should().ContainSingle().Which.CanceladoEm.Should().NotBeNull("a falta cancelou a conta (e liberou a chave)");
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, CDML.Aplicacao.Crm.PermissoesDoCrm.Ver, CDML.Aplicacao.Crm.PermissoesDoCrm.Operar]);
        var crm = await a.Servico<CDML.Aplicacao.Crm.IServicoDoCrm>().SincronizarAsync([c.Paciente]);
        crm.Sucesso.Should().BeTrue(crm.Mensagem);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());

        // Um encaixe ocupou o horário vago depois da falta: desfaz assim mesmo (o paciente está ali), com o aviso.
        var outro = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo do Encaixe", null, new DateOnly(1990, 1, 5),
            RecepcaoNoBancoTests.Cpf("518237462"), SexoDoPaciente.Masculino, "(11) 90000-0003", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        a.Relogio.Hoje = Hoje.AddDays(-1); // o relógio do teste não volta a hora: marca na véspera, como acima
        var encaixe = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(outro, c.Profissional, Hoje, new TimeOnly(8, 0), TipoDeAgendamento.Consulta, null, Encaixe: true));
        encaixe.Sucesso.Should().BeTrue(encaixe.Mensagem);
        a.Relogio.Hoje = Hoje;

        var r = await atendimento.DesfazerFaltaAsync(faltou);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Situacao.Should().Be(SituacaoDoAgendamento.Agendado);
        r.Valor.Sobreposicao.Should().Contain("Paciente Exemplo do Encaixe").And.Contain("08:00");
        var conta = (await TitulosAsync(a, faltou)).Should().ContainSingle(t => t.CanceladoEm == null, "a conta prevista volta").Subject;
        conta.Parcelas.Single().Valor.Should().Be(280m);
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(x => x.Acao == "recepcao.falta-desfeita" && x.EntidadeId == faltou);
        (trilha.Motivo, trilha.UsuarioNome).Should().Be((ServicoDoAtendimento.MotivoDaFaltaDesfeita, "Joana Recepção"));
        trilha.Resumo.Should().Contain("volta a agendado");
        (await a.Banco().Set<CDML.Dominio.Crm.InteracaoDoCrm>().CountAsync(i => i.AgendamentoId == faltou && i.Texto.StartsWith("Falta desfeita"))).Should().Be(1, "o CRM sabe que não precisa ligar");
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(faltou))!.Impedimento.Should().BeNull("o balcão cobra a mesma conta");

        // Desfazer de novo é recusado; faltar e desfazer outra vez não duplica a conta.
        (await atendimento.DesfazerFaltaAsync(faltou)).Sucesso.Should().BeFalse();
        (await atendimento.RegistrarFaltaAsync(faltou)).Sucesso.Should().BeTrue();
        var deNovo = await atendimento.DesfazerFaltaAsync(faltou);
        deNovo.Sucesso.Should().BeTrue(deNovo.Mensagem);
        (await TitulosAsync(a, faltou)).Count(t => t.CanceladoEm == null).Should().Be(1, "uma conta só por atendimento");
        (await a.Banco().Set<CDML.Dominio.Crm.InteracaoDoCrm>().CountAsync(i => i.AgendamentoId == faltou && i.Texto.StartsWith("Falta desfeita"))).Should().Be(1, "a nota entra uma vez");

        // A conta cancelada à mão (a gestora decidiu não cobrar) não volta com a falta desfeita.
        var cortesia = (await TitulosAsync(a, aMao)).Single();
        a.Usuario.Entrar("Renata Gestora", UsuarioFalso.TodasAsPermissoes);
        (await a.Servico<IServicoDeTitulos>().CancelarAsync(cortesia.Id, "Cortesia combinada com a direção")).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        (await atendimento.RegistrarFaltaAsync(aMao)).Sucesso.Should().BeTrue();
        var semConta = await atendimento.DesfazerFaltaAsync(aMao);
        semConta.Sucesso.Should().BeTrue(semConta.Mensagem);
        semConta.Valor!.Sobreposicao.Should().BeNull("o horário das 9h estava livre");
        (await TitulosAsync(a, aMao)).Should().ContainSingle().Which.CanceladoEm.Should().NotBeNull("a cancelada à mão fica cancelada, sem outra");

        // Dia passado: a falta fica.
        (await atendimento.RegistrarFaltaAsync(faltou)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = Hoje.AddDays(1);
        var ontem = await atendimento.DesfazerFaltaAsync(faltou);
        ontem.Sucesso.Should().BeFalse();
        ontem.Mensagem.Should().Contain("no dia do horário");
        (await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == faltou)).Situacao.Should().Be(SituacaoDoAgendamento.Faltou);
    }

    /// <summary>
    /// v110 (revisão da Qualidade): a conta que a falta cancelou volta com o valor dela. O combinado no "Ajustar valor" (R$ 150 com a
    /// tabela a R$ 280) não vira o da tabela; a cortesia volta a zero; a trilha da conta diz "na falta desfeita", com o motivo.
    /// </summary>
    [FatoComBanco]
    public async Task V110_desfazer_a_falta_mantem_o_valor_combinado_e_a_cortesia()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Relogio.Hoje = Hoje.AddDays(-1);
        var combinado = await MarcarAsync(c, Hoje, 8);
        var cortesia = await MarcarAsync(c, Hoje, 9);
        a.Relogio.Hoje = Hoje;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.AjustarValorDoAtendimento, PermissoesDaRecepcao.DarDesconto, .. DaRecepcao]);
        var troca = a.Servico<IServicoDaTrocaDeAtendimento>();
        foreach (var (ag, v, m) in new[] { (combinado, 150m, MotivoDoAjusteDeValor.Desconto), (cortesia, 0m, MotivoDoAjusteDeValor.Cortesia) })
        {
            var ajuste = await troca.AjustarValorAsync(ag, v, m, "Campanha fictícia");
            ajuste.Sucesso.Should().BeTrue(ajuste.Mensagem);
        }
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var atendimento = a.Servico<IServicoDoAtendimento>();

        foreach (var (ag, valor) in new[] { (combinado, 150m), (cortesia, 0m) })
        {
            (await atendimento.RegistrarFaltaAsync(ag)).Sucesso.Should().BeTrue();
            var r = await atendimento.DesfazerFaltaAsync(ag);
            r.Sucesso.Should().BeTrue(r.Mensagem);
            var viva = (await TitulosAsync(a, ag)).Should().ContainSingle(t => t.CanceladoEm == null).Subject;
            viva.ValorTotal.Should().Be(valor, "a conta volta como estava antes da falta, não pela tabela (R$ 280)");
        }

        var lancada = await a.Banco().Set<RegistroDeAuditoria>().Where(x => x.Acao == "titulo.lancado" && x.Resumo.Contains("na falta desfeita")).ToListAsync();
        lancada.Should().HaveCount(2).And.OnlyContain(x => x.Motivo == ServicoDoAtendimento.MotivoDaFaltaDesfeita, "a trilha diz a verdade: não é 'o preço não existia'");
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(combinado))!.Impedimento.Should().BeNull("o balcão cobra a conta de R$ 150");
    }

    [FatoComBanco]
    public async Task Remarcar_muda_o_vencimento_da_mesma_conta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await MarcarAsync(c, Hoje.AddDays(1), 9);
        var novoDia = Hoje.AddDays(5);
        var r = await a.Servico<IServicoDaAgenda>().RemarcarAsync(id, novoDia, new TimeOnly(14, 0), false);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var t = (await TitulosAsync(a, id)).Should().ContainSingle().Subject;
        t.Parcelas.Single().Vencimento.Should().Be(novoDia);
        t.Descricao.Should().Contain(novoDia.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture));
    }

    [FatoComBanco]
    public async Task Pacote_sem_medico_no_sistema_a_sessao_sai_na_chegada_uma_vez_e_falta_ou_cancelamento_nao_gastam()
    {
        // Dono, 25/11/2026: a clínica vende 10 sessões e desconta uma a cada vinda. Aqui a profissional não usa o sistema (a agenda
        // não tem usuário): ninguém finaliza, a sessão sai na chegada. O "atendido" da recepção não baixa outra.
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 3 sessões", TipoDeAgendamento.Consulta, null, 3, 600m, 90))).Valor;
        (await pacotes.VenderAsync(new VendaDePacote(c.Paciente, catalogo))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        a.Relogio.Hoje = Hoje.AddDays(-1);
        var veio = await MarcarAsync(c, Hoje, 8);
        var faltou = await MarcarAsync(c, Hoje, 9);
        a.Relogio.Hoje = Hoje;
        var futuro = await MarcarAsync(c, Hoje.AddDays(6), 9);
        Task<int> UsadasAsync() => a.Banco().Set<ConsumoDePacote>().CountAsync(x => x.DevolvidoEm == null);

        var atendimento = a.Servico<IServicoDoAtendimento>();
        (await atendimento.RegistrarChegadaAsync(veio, new ConferenciaDaChegada(null, null, null))).Sucesso.Should().BeTrue();
        (await UsadasAsync()).Should().Be(1, "sem médico no sistema, a sessão sai na chegada");
        var atendido = await atendimento.MarcarAtendidoAsync(veio);
        atendido.Sucesso.Should().BeTrue(atendido.Mensagem);
        (await UsadasAsync()).Should().Be(1, "o atendido não baixa a mesma vinda de novo");
        (await atendimento.RegistrarFaltaAsync(faltou)).Sucesso.Should().BeTrue();
        (await UsadasAsync()).Should().Be(1, "falta não gasta sessão");

        // Uma sessão que já saiu (pela porta do consultório) volta ao pacote se o horário for cancelado, com o motivo e a trilha.
        (await a.Servico<CDML.Aplicacao.Financeiro.Particular.IConsumoDePacote>().ConsumirPorAtendimentoAsync(futuro)).Valor.Should().NotBeNull();
        (await UsadasAsync()).Should().Be(2);
        (await a.Servico<IServicoDaAgenda>().CancelarAsync(futuro, "Paciente viajou")).Sucesso.Should().BeTrue();
        (await UsadasAsync()).Should().Be(1, "cancelamento devolve a sessão");
        (await a.Banco().Set<ConsumoDePacote>().SingleAsync(x => x.AgendamentoId == futuro)).MotivoDaDevolucao
            .Should().Be(CDML.Aplicacao.Financeiro.Particular.SessaoNoAtendimento.MotivoDoCancelamento);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "pacote.sessao.consumida")).Should().Be(2);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "pacote.sessao.devolvida")).Should().Be(1);

        // Aviso: das 3 sessões, 1 usada; restam 2 (o padrão avisa com 2): a recepção vê no sino e na ficha.
        var acabando = await pacotes.AcabandoAsync();
        acabando.Should().ContainSingle().Which.Frase.Should().Be("Pacote de Paciente Exemplo Prevista: restam 2 sessões");
        (await pacotes.DoPacienteAsync(c.Paciente)).Single().Should().Match<PacoteDoPacienteNaTela>(p => p.Acabando && !p.Vencendo && p.Saldo == "1 de 3");
        var linha = (await a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje)).Itens.Single(x => x.AgendamentoId == veio);
        linha.Pacote.Should().Be("Pacote Consultas · 3 sessões · sessão 1 de 3 · restam 2");
    }

    [FatoComBanco]
    public async Task Pacote_que_cobre_nao_gera_conta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 3 sessões", TipoDeAgendamento.Consulta, null, 3, 600m, 90))).Valor;
        (await pacotes.VenderAsync(new VendaDePacote(c.Paciente, catalogo))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());

        var id = await MarcarAsync(c, Hoje.AddDays(6), 11);
        (await TitulosAsync(a, id)).Should().BeEmpty("a sessão sai do pacote; nada a receber do atendimento");
    }
}
