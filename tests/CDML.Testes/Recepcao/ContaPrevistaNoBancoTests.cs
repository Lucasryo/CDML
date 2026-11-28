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
    public async Task Preco_por_especialidade_e_tipo_de_atendimento_a_conta_prevista_sai_com_o_preco_certo()
    {
        // Dono, 24/11/2026: "Cardiologia · Consulta R$ 250; Cardiologia · Retorno R$ 0". Aqui, com a Clínica geral do cenário.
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
        foreach (var (valor, especialidade, tipo) in new (decimal, string?, Guid?)[] { (250m, "Clínica geral", consultaDaAgenda.Id), (0m, "clínica geral", retornoDaAgenda.Id), (230m, "Clínica geral", null) })
        {
            var r = await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", valor, new DateOnly(2026, 1, 1), especialidade, tipo));
            r.Sucesso.Should().BeTrue(r.Mensagem);
        }

        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 100m, new DateOnly(2026, 1, 1), null, Guid.NewGuid())))
            .Campo.Should().Be("tipoDeAtendimento");
        var lida = await tabela.LerAsync();
        lida.Especialidades.Should().Contain("Clínica geral");
        lida.TiposDeAtendimento.Select(t => t.Rotulo).Should().Contain(["Consulta clínica (teste)", "Retorno clínico (teste)"]);
        lida.Precos.Should().ContainSingle(p => p.Valor == 250m).Which.Should().Match<PrecoNaTabela>(p => p.Especialidade == "Clínica geral" && p.TipoDeAtendimento == "Consulta clínica (teste)");
        lida.Precos.Count(p => p.Vigente).Should().Be(4, "o geral de antes segue; cada chave tem o seu preço");

        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        async Task<decimal?> PrevistaAsync(DateOnly dia, int hora, Guid? tipoDaAgenda)
        {
            var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null,
                TipoDeAtendimentoId: tipoDaAgenda));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return (await TitulosAsync(a, r.Valor!.AgendamentoId)).SingleOrDefault()?.Parcelas.Single().Valor;
        }

        (await PrevistaAsync(Hoje.AddDays(4), 9, consultaDaAgenda.Id)).Should().Be(250m, "especialidade do profissional + tipo de atendimento");
        (await PrevistaAsync(Hoje.AddDays(4), 10, null)).Should().Be(230m, "só a especialidade");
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
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Exame, null, null, "x", 1m, new DateOnly(2026, 1, 1), "Clínica geral", ultrassom.Id)))
            .Campo.Should().Be("especialidade");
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
