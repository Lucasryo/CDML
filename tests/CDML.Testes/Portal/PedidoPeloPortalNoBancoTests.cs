using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Portal;

/// <summary>
/// O pedido de agendamento pelo portal (dono, 22/11/2026) num PostgreSQL de verdade (dados fictícios): o pedido reserva o horário
/// sem criar agendamento nem PIX; a recepção aceita (vira o agendamento com a conta prevista e o PIX aparece), recusa com motivo
/// ou propõe outro horário; sem resposta, expira e o horário volta. Quinta, 12/11/2026, 9h; a Dra. atende das 8h às 17h, 30 min.
/// </summary>
public class PedidoPeloPortalNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Amanha = new(2026, 11, 13);

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Outra, Guid PacienteA, Guid PacienteB);

    private static DadosDoPaciente Paciente(string nome, string cpf) =>
        new(nome, null, new DateOnly(1982, 4, 2), cpf, SexoDoPaciente.Feminino, "(11) 90000-0003", null, null, null, false, false, false, null, null, null, null, null, null);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var cad = a.Servico<IServicoDeCadastrosDoFaturamento>();
        var prof = (await cad.CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Pedido", "CRM", "765431", "SP", "225125", "Clínica geral"))).Valor;
        var outra = (await cad.CriarProfissionalAsync(new DadosDoProfissional("Dra. Outra Pedido", "CRM", "765430", "SP", "225125", "Clínica geral"))).Valor;
        Recepcao(a);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(outra, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        var pacientes = a.Servico<IServicoDePacientes>();
        var pa = (await pacientes.CadastrarAsync(Paciente("Ana Fictícia Pedido", RecepcaoNoBancoTests.Cpf("314159261")))).Valor;
        var pb = (await pacientes.CadastrarAsync(Paciente("Bruna Fictícia Pedido", RecepcaoNoBancoTests.Cpf("271828181")))).Valor;

        var banco = a.Banco();
        var autor = new Autor(null, "Renata Gestora");
        var agora = new DateTimeOffset(Hoje.ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(-3));
        banco.Add(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, null, "Consulta particular", 180m, new DateOnly(2026, 1, 1), autor, agora));
        var config = await banco.Set<ConfiguracaoDoFinanceiro>().FirstOrDefaultAsync();
        if (config is null)
        {
            config = ConfiguracaoDoFinanceiro.Padrao();
            banco.Add(config);
        }

        config.DefinirRecebedor("contato@clinica-ficticia.invalid", "CLINICA FICTICIA", "SAO PAULO", null, null);
        await banco.SaveChangesAsync();
        return new Cenario(a, prof, outra, pa, pb);
    }

    private static void Recepcao(AmbienteComBanco a) =>
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda]);

    [FatoComBanco]
    public async Task Pedir_reserva_o_horario_sem_agendamento_nem_pix_e_aceitar_vira_o_agendamento_com_o_pix()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var pedidos = a.Servico<IServicoDosPedidosDoPortal>();
        var portal = a.Servico<IServicoDoPortalDoPaciente>();

        var r = await pedidos.PedirAsync(c.PacienteA, c.Profissional, TipoDeAgendamento.Consulta, Amanha, new TimeOnly(9, 0));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Situacao.Should().Be("Aguardando a clínica confirmar");
        (await a.Banco().Set<Agendamento>().CountAsync(x => x.PacienteId == c.PacienteA)).Should().Be(0, "pedido não é marcação");
        (await portal.PendenciasAsync(c.PacienteA)).Should().BeEmpty("ninguém paga por pedido que pode ser recusado");

        // O horário fica reservado para todos: o portal de outra paciente e a agenda da recepção não o oferecem.
        (await portal.HorariosLivresAsync(c.Profissional, Amanha)).Should().NotContain(new TimeOnly(9, 0));
        (await a.Servico<IConsultasDaRecepcao>().HorariosLivresAsync(c.Profissional, Amanha)).Should().NotContain(new TimeOnly(9, 0));
        (await pedidos.PedirAsync(c.PacienteB, c.Profissional, TipoDeAgendamento.Consulta, Amanha, new TimeOnly(9, 0))).Campo.Should().Be("inicio");
        var marcarPorCima = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.PacienteB, c.Profissional, Amanha, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null));
        marcarPorCima.Sucesso.Should().BeFalse("a recepção também não marca por cima da reserva");
        marcarPorCima.Mensagem.Should().Contain("Pedido do portal");

        var painel = await pedidos.PainelAsync();
        painel.EsperamARecepcao.Should().Be(1);
        (await pedidos.EsperamARecepcaoAsync()).Should().Be(1);

        var aceito = await pedidos.AceitarAsync(r.Valor.Id);
        aceito.Sucesso.Should().BeTrue(aceito.Mensagem);
        var ag = await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == aceito.Valor);
        (ag.Situacao, ag.Data, ag.Inicio, ag.ConvenioId).Should().Be((SituacaoDoAgendamento.Agendado, Amanha, new TimeOnly(9, 0), (Guid?)null));
        (await portal.PendenciasAsync(c.PacienteA)).Should().ContainSingle(p => p.AgendamentoId == ag.Id && p.Valor == 180m && p.Pix != null,
            "aceito, o PIX aparece, como na marcação de antes");
        (await pedidos.DoPacienteAsync(c.PacienteA)).Single().Situacao.Should().Be("Confirmado");
        (await pedidos.EsperamARecepcaoAsync()).Should().Be(0);
        (await pedidos.AceitarAsync(r.Valor.Id)).Mensagem.Should().Contain("já foi aceito");
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(x => x.EntidadeId == r.Valor.Id).Select(x => x.Acao).ToListAsync();
        trilha.Should().Contain(["portal.pedido.criado", "portal.pedido.aceito", "portal.pedido.aviso"]);
    }

    [FatoComBanco]
    public async Task Recusar_pede_motivo_solta_o_horario_e_o_paciente_ve_o_motivo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var pedidos = a.Servico<IServicoDosPedidosDoPortal>();
        var id = (await pedidos.PedirAsync(c.PacienteA, c.Profissional, TipoDeAgendamento.Consulta, Amanha, new TimeOnly(10, 0))).Valor!.Id;
        (await pedidos.RecusarAsync(id, " ")).Campo.Should().Be("motivo");
        (await pedidos.RecusarAsync(id, "A doutora estará em congresso")).Sucesso.Should().BeTrue();
        var noPortal = (await pedidos.DoPacienteAsync(c.PacienteA)).Single();
        (noPortal.Situacao, noPortal.Motivo).Should().Be(("Recusado", "A doutora estará em congresso"));
        (await a.Servico<IServicoDoPortalDoPaciente>().HorariosLivresAsync(c.Profissional, Amanha)).Should().Contain(new TimeOnly(10, 0), "recusado, o horário volta");
    }

    [FatoComBanco]
    public async Task Propor_outro_horario_reserva_o_novo_e_o_paciente_aceita_ou_recusa()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var pedidos = a.Servico<IServicoDosPedidosDoPortal>();
        var portal = a.Servico<IServicoDoPortalDoPaciente>();
        var id = (await pedidos.PedirAsync(c.PacienteA, c.Profissional, TipoDeAgendamento.Consulta, Amanha, new TimeOnly(11, 0))).Valor!.Id;
        var proposta = await pedidos.ProporAsync(id, c.Outra, TipoDeAgendamento.Consulta, Amanha, new TimeOnly(14, 0), "A Dra. Outra atende às 14h");
        proposta.Sucesso.Should().BeTrue(proposta.Mensagem);
        (await portal.HorariosLivresAsync(c.Profissional, Amanha)).Should().Contain(new TimeOnly(11, 0), "a reserva passou para o proposto");
        (await portal.HorariosLivresAsync(c.Outra, Amanha)).Should().NotContain(new TimeOnly(14, 0));
        var visto = (await pedidos.DoPacienteAsync(c.PacienteA)).Single();
        (visto.Situacao, visto.Proposta!.Profissional, visto.Proposta.Inicio).Should().Be(("Nova proposta", "Dra. Outra Pedido", new TimeOnly(14, 0)));
        (await pedidos.ResponderPropostaAsync(c.PacienteB, id, true)).Sucesso.Should().BeFalse("só o próprio paciente responde");

        var aceitou = await pedidos.ResponderPropostaAsync(c.PacienteA, id, true);
        aceitou.Sucesso.Should().BeTrue(aceitou.Mensagem);
        var ag = await a.Banco().Set<Agendamento>().SingleAsync(x => x.PacienteId == c.PacienteA);
        (ag.ProfissionalId, ag.Inicio).Should().Be((c.Outra, new TimeOnly(14, 0)));

        // A segunda paciente recusa a proposta: o horário proposto volta a ficar livre.
        var id2 = (await pedidos.PedirAsync(c.PacienteB, c.Profissional, TipoDeAgendamento.Consulta, Amanha, new TimeOnly(15, 0))).Valor!.Id;
        (await pedidos.ProporAsync(id2, c.Profissional, TipoDeAgendamento.Consulta, Amanha, new TimeOnly(16, 0), null)).Sucesso.Should().BeTrue();
        (await pedidos.ResponderPropostaAsync(c.PacienteB, id2, false)).Valor!.Situacao.Should().Be("Você recusou a proposta");
        (await portal.HorariosLivresAsync(c.Profissional, Amanha)).Should().Contain([new TimeOnly(15, 0), new TimeOnly(16, 0)]);
    }

    [FatoComBanco]
    public async Task Sem_resposta_no_prazo_o_pedido_expira_e_o_horario_volta_com_a_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var pedidos = a.Servico<IServicoDosPedidosDoPortal>();
        (await pedidos.DefinirPreferenciasAsync(0, [])).Campo.Should().Be("horas");
        (await pedidos.DefinirPreferenciasAsync(2, [TipoDeAgendamento.Retorno])).Sucesso.Should().BeTrue();
        (await pedidos.TiposNoPortalAsync()).Should().Equal(TipoDeAgendamento.Consulta, TipoDeAgendamento.Retorno);
        (await pedidos.PedirAsync(c.PacienteA, c.Profissional, TipoDeAgendamento.Exame, Amanha, new TimeOnly(10, 30))).Campo.Should().Be("tipo", "exame não foi liberado");
        var r = await pedidos.PedirAsync(c.PacienteA, c.Profissional, TipoDeAgendamento.Retorno, Amanha, new TimeOnly(10, 30));
        r.Valor!.ExpiraEm.Should().Be(a.Relogio.Agora.AddHours(2), "a clínica configurou 2 h de reserva");

        (await pedidos.ExpirarVencidosAsync()).Should().Be(0);
        a.Relogio.Hoje = Amanha; // um dia depois, às 10h: bem passado o prazo de 2 h
        (await pedidos.DoPacienteAsync(c.PacienteA)).Single().Situacao.Should().Be("Expirou", "a tela já diz pelo prazo");
        (await pedidos.AceitarAsync(r.Valor.Id)).Mensagem.Should().Contain("expirou");
        (await pedidos.ExpirarVencidosAsync()).Should().Be(1);
        (await a.Banco().Set<PedidoDeAgendamento>().SingleAsync(x => x.Id == r.Valor.Id)).Situacao.Should().Be(SituacaoDoPedidoDoPortal.Expirado);
        (await a.Servico<IServicoDoPortalDoPaciente>().HorariosLivresAsync(c.Profissional, Amanha)).Should().Contain(new TimeOnly(10, 30));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.EntidadeId == r.Valor.Id && x.Acao == "portal.pedido.expirado")).Should().Be(1);
        (await pedidos.ExpirarVencidosAsync()).Should().Be(0, "expira uma vez só");
    }

    [FatoComBanco]
    public async Task Os_limites_de_antes_valem_e_o_pedido_conta_neles()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var pedidos = a.Servico<IServicoDosPedidosDoPortal>();
        (await pedidos.PedirAsync(c.PacienteA, c.Profissional, TipoDeAgendamento.Consulta, Hoje.AddDays(61), new TimeOnly(9, 0))).Campo.Should().Be("data");
        (await pedidos.PedirAsync(c.PacienteA, c.Profissional, TipoDeAgendamento.Consulta, Amanha, new TimeOnly(9, 0))).Sucesso.Should().BeTrue();
        (await pedidos.PedirAsync(c.PacienteA, c.Profissional, TipoDeAgendamento.Consulta, Amanha, new TimeOnly(10, 0))).Mensagem.Should().Contain("neste dia");
        (await pedidos.PedirAsync(c.PacienteA, c.Outra, TipoDeAgendamento.Consulta, Amanha, new TimeOnly(10, 0))).Sucesso.Should().BeTrue();
        (await pedidos.PedirAsync(c.PacienteA, c.Profissional, TipoDeAgendamento.Consulta, new DateOnly(2026, 11, 16), new TimeOnly(9, 0))).Sucesso.Should().BeTrue();
        (await pedidos.PedirAsync(c.PacienteA, c.Outra, TipoDeAgendamento.Consulta, new DateOnly(2026, 11, 17), new TimeOnly(9, 0))).Mensagem.Should().Contain("3 consultas ou pedidos");
    }
}
