using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Acesso;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Portal;

/// <summary>
/// v111: "Cheguei", "Vou me atrasar", confirmar presença e a vez, pelo portal, num PostgreSQL de verdade (dados fictícios). Quinta,
/// 12/11/2026; a Dra. atende das 8h às 17h, de 30 em 30 min. A Ana tem horário às 09:00; a Bruna, às 09:30. O aviso NUNCA muda o
/// agendamento; a consulta de outro paciente responde como se não existisse.
/// </summary>
public class AvisosDoPacienteNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Amanha = new(2026, 11, 13);

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Ana, Guid Bruna, Guid DaAna, Guid DaBruna, Guid DaAnaAmanha);

    private static DadosDoPaciente Paciente(string nome, string cpf) =>
        new(nome, null, new DateOnly(1982, 4, 2), cpf, SexoDoPaciente.Feminino, "(11) 90000-0003", null, null, null, false, false, false, null, null, null, null, null, null);

    private static void Recepcao(AmbienteComBanco a) =>
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda,
            PermissoesDaRecepcao.RegistrarChegada]);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        a.Relogio.Hora = new TimeOnly(7, 0);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Aviso", "CRM", "765421", "SP", "225125", "Clínica geral"))).Valor;
        Recepcao(a);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        var pacientes = a.Servico<IServicoDePacientes>();
        var ana = (await pacientes.CadastrarAsync(Paciente("Ana Fictícia Aviso", RecepcaoNoBancoTests.Cpf("314159262")))).Valor;
        var bruna = (await pacientes.CadastrarAsync(Paciente("Bruna Fictícia Aviso", RecepcaoNoBancoTests.Cpf("271828182")))).Valor;
        var daAna = await MarcarAsync(a, ana, prof, Hoje, new TimeOnly(9, 0));
        var daBruna = await MarcarAsync(a, bruna, prof, Hoje, new TimeOnly(9, 30));
        var daAnaAmanha = await MarcarAsync(a, ana, prof, Amanha, new TimeOnly(10, 0));
        return new Cenario(a, prof, ana, bruna, daAna, daBruna, daAnaAmanha);
    }

    private static async Task<Guid> MarcarAsync(AmbienteComBanco a, Guid paciente, Guid profissional, DateOnly dia, TimeOnly inicio)
    {
        var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, profissional, dia, inicio, TipoDeAgendamento.Consulta, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    private static Task<Agendamento> AgendamentoAsync(AmbienteComBanco a, Guid id) => a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == id);

    [FatoComBanco]
    public async Task Cheguei_so_vale_na_janela_cria_o_aviso_para_a_recepcao_e_nao_registra_a_chegada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var avisos = a.Servico<IServicoDosAvisosDoPaciente>();

        // 07:59: um minuto antes de a janela abrir. O botão não aparece e o serviço recusa.
        a.Relogio.Hora = new TimeOnly(7, 59);
        (await avisos.ConsultasComAcoesAsync(c.Ana)).Single(x => x.AgendamentoId == c.DaAna).PodeAvisarChegada.Should().BeFalse();
        var cedo = await avisos.AvisarChegadaAsync(c.Ana, c.DaAna);
        cedo.Sucesso.Should().BeFalse();
        cedo.Mensagem.Should().Be(ServicoDosAvisosDoPaciente.FraseForaDaJanela);
        (await a.Banco().Set<AvisoDoPaciente>().CountAsync()).Should().Be(0, "fora da janela nada é gravado");

        // 08:41: dentro da janela.
        a.Relogio.Hora = new TimeOnly(8, 41);
        (await avisos.ConsultasComAcoesAsync(c.Ana)).Single(x => x.AgendamentoId == c.DaAna).PodeAvisarChegada.Should().BeTrue();
        var r = await avisos.AvisarChegadaAsync(c.Ana, c.DaAna);
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var gravado = await a.Banco().Set<AvisoDoPaciente>().SingleAsync();
        (gravado.AgendamentoId, gravado.PacienteId).Should().Be((c.DaAna, c.Ana));
        gravado.ChegadaAvisadaEm.Should().Be(a.Relogio.Agora, "guarda quando avisou");
        var ag = await AgendamentoAsync(a, c.DaAna);
        (ag.Situacao, ag.ChegouEm, ag.Inicio).Should().Be((SituacaoDoAgendamento.Agendado, (DateTimeOffset?)null, new TimeOnly(9, 0)),
            "o aviso NÃO registra a chegada: quem registra é a recepção");

        // A recepção vê o aviso na linha do horário (com o nome e a hora), e só o da Ana.
        var naRecepcao = await avisos.DoDiaNaRecepcaoAsync(Hoje);
        naRecepcao.Should().ContainSingle();
        (naRecepcao[0].AgendamentoId, naRecepcao[0].Paciente, naRecepcao[0].ChegadaAvisadaEm).Should().Be((c.DaAna, "Ana Fictícia Aviso", (DateTimeOffset?)a.Relogio.Agora));
        (await a.Banco().Set<RegistroDeAuditoria>().Where(x => x.EntidadeId == c.DaAna && x.Acao == "portal.aviso-de-chegada").Select(x => x.Resumo).SingleAsync())
            .Should().Contain("avisou pelo portal que chegou às 08:41");

        // No portal: o botão some, fica a frase com a hora.
        var cartao = (await avisos.ConsultasComAcoesAsync(c.Ana)).Single(x => x.AgendamentoId == c.DaAna);
        (cartao.PodeAvisarChegada, cartao.PodeAvisarAtraso, cartao.ChegadaAvisadaEm).Should().Be((false, false, (DateTimeOffset?)a.Relogio.Agora));

        // Um aviso por consulta: o segundo toque é recusado e a hora do primeiro fica.
        a.Relogio.Hora = new TimeOnly(8, 50);
        var deNovo = await avisos.AvisarChegadaAsync(c.Ana, c.DaAna);
        deNovo.Sucesso.Should().BeFalse();
        deNovo.Mensagem.Should().Be(RegrasDoAvisoDoPaciente.FraseJaAvisou);
        (await a.Banco().Set<AvisoDoPaciente>().SingleAsync()).ChegadaAvisadaEm!.Value.ToOffset(TimeSpan.FromHours(-3)).TimeOfDay.Should().Be(new TimeSpan(8, 41, 0));

        // 09:31: passou do horário da Bruna (09:30). O botão some e o serviço recusa.
        a.Relogio.Hora = new TimeOnly(9, 31);
        (await avisos.ConsultasComAcoesAsync(c.Bruna)).Where(x => x.AgendamentoId == c.DaBruna).Should().OnlyContain(x => !x.PodeAvisarChegada);
        (await avisos.AvisarChegadaAsync(c.Bruna, c.DaBruna)).Mensagem.Should().Be(ServicoDosAvisosDoPaciente.FraseForaDaJanela);

        // A consulta de amanhã não tem "Cheguei" hoje.
        a.Relogio.Hora = new TimeOnly(9, 40);
        (await avisos.AvisarChegadaAsync(c.Ana, c.DaAnaAmanha)).Mensagem.Should().Be(ServicoDosAvisosDoPaciente.FraseForaDaJanela);
        (await a.Banco().Set<AvisoDoPaciente>().CountAsync()).Should().Be(1);
    }

    [FatoComBanco]
    public async Task O_indice_unico_segura_dois_avisos_para_a_mesma_consulta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var banco = a.Banco();
        banco.Add(AvisoDoPaciente.Novo(c.DaAna, c.Ana, a.Relogio.Agora));
        await banco.SaveChangesAsync();
        var outro = a.Banco();
        outro.Add(AvisoDoPaciente.Novo(c.DaAna, c.Ana, a.Relogio.Agora));
        await FluentActions.Awaiting(() => outro.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>("uma linha de avisos por agendamento");
    }

    [FatoComBanco]
    public async Task Paciente_nao_avisa_nem_confirma_nem_ve_a_consulta_de_outro()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var avisos = a.Servico<IServicoDosAvisosDoPaciente>();
        a.Relogio.Hora = new TimeOnly(8, 30);

        // A Bruna tenta mexer na consulta da Ana (o Id certo, o paciente errado): tudo responde "não encontrada".
        foreach (var r in new[]
                 {
                     await avisos.AvisarChegadaAsync(c.Bruna, c.DaAna),
                     await avisos.AvisarAtrasoAsync(c.Bruna, c.DaAna, 20),
                     await avisos.ConfirmarPresencaAsync(c.Bruna, c.DaAna),
                     await avisos.ConfirmarPresencaAsync(c.Bruna, c.DaAnaAmanha),
                     await avisos.AvisarChegadaAsync(c.Bruna, Guid.NewGuid()),
                 })
        {
            r.Sucesso.Should().BeFalse();
            r.Mensagem.Should().Be(ServicoDosAvisosDoPaciente.FraseNaoEncontrada, "a consulta de outro responde igual à que não existe");
        }

        (await a.Banco().Set<AvisoDoPaciente>().CountAsync()).Should().Be(0);
        (await AgendamentoAsync(a, c.DaAna)).Situacao.Should().Be(SituacaoDoAgendamento.Agendado);
        (await AgendamentoAsync(a, c.DaAnaAmanha)).Situacao.Should().Be(SituacaoDoAgendamento.Agendado);

        // Cada uma só vê as próprias consultas.
        (await avisos.ConsultasComAcoesAsync(c.Bruna)).Select(x => x.AgendamentoId).Should().Equal(c.DaBruna);
        (await avisos.ConsultasComAcoesAsync(c.Ana)).Select(x => x.AgendamentoId).Should().Equal(c.DaAna, c.DaAnaAmanha);

        // O aviso da Ana não aparece para a Bruna.
        (await avisos.AvisarChegadaAsync(c.Ana, c.DaAna)).Sucesso.Should().BeTrue();
        (await avisos.ConsultasComAcoesAsync(c.Bruna)).Should().OnlyContain(x => x.ChegadaAvisadaEm == null);
    }

    [FatoComBanco]
    public async Task Vou_me_atrasar_vira_selo_na_recepcao_e_nao_muda_horario_nem_situacao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var avisos = a.Servico<IServicoDosAvisosDoPaciente>();
        a.Relogio.Hora = new TimeOnly(7, 30);

        (await avisos.AvisarAtrasoAsync(c.Ana, c.DaAna, 15)).Mensagem.Should().Be("Escolha 10, 20 ou 30 minutos.");
        (await avisos.AvisarAtrasoAsync(c.Ana, c.DaAnaAmanha, 20)).Sucesso.Should().BeFalse("só no dia da consulta");
        (await a.Banco().Set<AvisoDoPaciente>().CountAsync()).Should().Be(0);

        var r = await avisos.AvisarAtrasoAsync(c.Ana, c.DaAna, 20);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var ag = await AgendamentoAsync(a, c.DaAna);
        (ag.Situacao, ag.Data, ag.Inicio).Should().Be((SituacaoDoAgendamento.Agendado, Hoje, new TimeOnly(9, 0)), "não muda horário nem situação");
        var naRecepcao = (await avisos.DoDiaNaRecepcaoAsync(Hoje)).Single();
        (naRecepcao.AgendamentoId, naRecepcao.AtrasoEmMinutos, naRecepcao.ChegadaAvisadaEm).Should().Be((c.DaAna, 20, (DateTimeOffset?)null));
        (await avisos.ConsultasComAcoesAsync(c.Ana)).Single(x => x.AgendamentoId == c.DaAna).AtrasoAvisado.Should().Be(20);

        // Mudou de ideia: o último aviso vale, na mesma linha (uma por consulta).
        (await avisos.AvisarAtrasoAsync(c.Ana, c.DaAna, 30)).Sucesso.Should().BeTrue();
        (await a.Banco().Set<AvisoDoPaciente>().SingleAsync()).AtrasoEmMinutos.Should().Be(30);

        // Chegou e avisou: o selo da chegada toma o lugar do atraso; atraso depois da chegada avisada é recusado.
        a.Relogio.Hora = new TimeOnly(8, 55);
        (await avisos.AvisarChegadaAsync(c.Ana, c.DaAna)).Sucesso.Should().BeTrue();
        (await avisos.AvisarAtrasoAsync(c.Ana, c.DaAna, 10)).Sucesso.Should().BeFalse();
        var depois = (await avisos.DoDiaNaRecepcaoAsync(Hoje)).Single();
        (depois.ChegadaAvisadaEm.HasValue, depois.AtrasoEmMinutos).Should().Be((true, (int?)null));

        // 30 minutos depois do horário da Bruna (09:30) ainda vale; às 10:01, não.
        a.Relogio.Hora = new TimeOnly(10, 0);
        (await avisos.AvisarAtrasoAsync(c.Bruna, c.DaBruna, 10)).Sucesso.Should().BeTrue();
        a.Relogio.Hora = new TimeOnly(10, 1);
        (await avisos.AvisarAtrasoAsync(c.Bruna, c.DaBruna, 20)).Sucesso.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Confirmar_presenca_usa_a_confirmacao_da_agenda_e_assina_como_paciente()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var avisos = a.Servico<IServicoDosAvisosDoPaciente>();
        a.Relogio.Hora = new TimeOnly(8, 0);

        (await avisos.ConsultasComAcoesAsync(c.Ana)).Single(x => x.AgendamentoId == c.DaAnaAmanha).PodeConfirmar.Should().BeTrue();
        var r = await avisos.ConfirmarPresencaAsync(c.Ana, c.DaAnaAmanha);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var ag = await AgendamentoAsync(a, c.DaAnaAmanha);
        (ag.Situacao, ag.ConfirmadoPorNome, ag.ConfirmadoEm).Should().Be((SituacaoDoAgendamento.Confirmado, "Paciente, pelo portal", (DateTimeOffset?)a.Relogio.Agora));
        (await a.Banco().Set<RegistroDeAuditoria>().AnyAsync(x => x.EntidadeId == c.DaAnaAmanha && x.Acao == "agenda.confirmado")).Should().BeTrue();
        (await avisos.ConsultasComAcoesAsync(c.Ana)).Should().NotContain(x => x.AgendamentoId == c.DaAnaAmanha, "confirmada e fora do dia: não há mais o que fazer no cartão");
        (await avisos.ConfirmarPresencaAsync(c.Ana, c.DaAnaAmanha)).Mensagem.Should().Be("Este horário já está confirmado.");

        // Depois do horário, a consulta de hoje não se confirma mais pelo portal.
        a.Relogio.Hora = new TimeOnly(9, 5);
        (await avisos.ConfirmarPresencaAsync(c.Ana, c.DaAna)).Sucesso.Should().BeFalse();
        (await AgendamentoAsync(a, c.DaAna)).Situacao.Should().Be(SituacaoDoAgendamento.Agendado);
    }

    [FatoComBanco]
    public async Task Depois_da_chegada_registrada_o_selo_sai_e_o_portal_mostra_a_vez_sem_nome_de_ninguem()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var avisos = a.Servico<IServicoDosAvisosDoPaciente>();
        a.Relogio.Hora = new TimeOnly(8, 45);
        (await avisos.AvisarChegadaAsync(c.Ana, c.DaAna)).Sucesso.Should().BeTrue();
        (await avisos.ConsultasComAcoesAsync(c.Ana)).Single(x => x.AgendamentoId == c.DaAna).Vez.Should().BeNull("a vez só depois da chegada registrada pela recepção");

        // A recepção confirma a chegada da Ana (08:50) e depois a da Bruna (08:55), pelo fluxo de sempre.
        var atendimento = a.Servico<IServicoDoAtendimento>();
        a.Relogio.Hora = new TimeOnly(8, 50);
        (await atendimento.RegistrarChegadaAsync(c.DaAna, new ConferenciaDaChegada("(11) 90000-0003", null, null))).Sucesso.Should().BeTrue();
        (await avisos.DoDiaNaRecepcaoAsync(Hoje)).Should().BeEmpty("chegada registrada: o selo do aviso sai da linha");
        a.Relogio.Hora = new TimeOnly(8, 55);
        (await atendimento.RegistrarChegadaAsync(c.DaBruna, new ConferenciaDaChegada("(11) 90000-0003", null, null))).Sucesso.Should().BeTrue();

        // 08:58. Ana (09:00): ninguém antes; faltam 2 min para o horário, para cima de 5 em 5 = 5.
        // Bruna (09:30): a Ana antes (30 min de consulta); faltam 32 min para o horário dela; para cima = 35.
        a.Relogio.Hora = new TimeOnly(8, 58);
        var daAna = (await avisos.ConsultasComAcoesAsync(c.Ana)).Single(x => x.AgendamentoId == c.DaAna);
        (daAna.NaClinica, daAna.Vez, daAna.PodeAvisarChegada, daAna.ChegadaAvisadaEm).Should().Be((true, new VezEstimada(0, 5), false, (DateTimeOffset?)null));
        var daBruna = (await avisos.ConsultasComAcoesAsync(c.Bruna)).Single(x => x.AgendamentoId == c.DaBruna);
        daBruna.Vez.Should().Be(new VezEstimada(1, 35));
        RegrasDoAvisoDoPaciente.FraseDaVez(daBruna.Vez!).Should().Be("1 pessoa antes de você · cerca de 35 min");
        daBruna.ToString().Should().NotContain("Ana", "nenhum nome de outro paciente chega ao portal");

        // 09:40: as duas já na vez. Bruna: a consulta da Ana (30 min) antes = 30.
        a.Relogio.Hora = new TimeOnly(9, 40);
        (await avisos.ConsultasComAcoesAsync(c.Bruna)).Single(x => x.AgendamentoId == c.DaBruna).Vez.Should().Be(new VezEstimada(1, 30));
    }

    [FatoComBanco]
    public async Task A_recepcao_precisa_de_permissao_e_o_recurso_desligado_some_do_portal_e_recusa()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var avisos = a.Servico<IServicoDosAvisosDoPaciente>();
        a.Relogio.Hora = new TimeOnly(8, 30);

        a.Usuario.Entrar("Pessoa Sem Recepção", []);
        await FluentActions.Awaiting(() => avisos.DoDiaNaRecepcaoAsync(Hoje)).Should().ThrowAsync<UnauthorizedAccessException>();

        // "Cheguei" desligado em Configuração › Recursos: o botão some e o envio direto é recusado; o atraso continua.
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoAcesso.ConfigurarRecursos, PermissoesDaRecepcao.Ver]);
        var ambiente = a.Servico<AmbienteDosRecursos>().Nome;
        (await a.Servico<IAdministracaoDeRecursos>().MudarAsync(new MudancaPedida(RecursosDoPortalChegada.Cheguei, EscopoDoRecurso.Ambiente, ambiente, false, "Teste"))).Sucesso.Should().BeTrue();
        var desligado = a.Servico<IServicoDosAvisosDoPaciente>();
        var cartao = (await desligado.ConsultasComAcoesAsync(c.Ana)).Single(x => x.AgendamentoId == c.DaAna);
        (cartao.PodeAvisarChegada, cartao.PodeAvisarAtraso).Should().Be((false, true));
        (await desligado.AvisarChegadaAsync(c.Ana, c.DaAna)).Mensagem.Should().Be(ServicoDosAvisosDoPaciente.FraseDesligado);
        (await a.Banco().Set<AvisoDoPaciente>().CountAsync()).Should().Be(0);
    }

    [FatoComBanco]
    public async Task Remarcado_para_outro_dia_o_aviso_antigo_nao_vale_o_selo_some_e_o_paciente_avisa_de_novo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var avisos = a.Servico<IServicoDosAvisosDoPaciente>();
        var novoDia = new DateOnly(2026, 11, 16); // segunda-feira (a Ana já tem outro horário na sexta)
        a.Relogio.Hora = new TimeOnly(8, 30);
        (await avisos.AvisarChegadaAsync(c.Ana, c.DaAna)).Sucesso.Should().BeTrue();
        (await avisos.AvisarAtrasoAsync(c.Bruna, c.DaBruna, 20)).Sucesso.Should().BeTrue();
        (await avisos.DoDiaNaRecepcaoAsync(Hoje)).Should().HaveCount(2);

        // A recepção remarca as duas para segunda (o agendamento mantém o Id): o selo sai de hoje e NÃO aparece no dia novo.
        var agenda = a.Servico<IServicoDaAgenda>();
        (await agenda.RemarcarAsync(c.DaAna, novoDia, new TimeOnly(9, 0), false)).Sucesso.Should().BeTrue();
        (await agenda.RemarcarAsync(c.DaBruna, novoDia, new TimeOnly(9, 30), false)).Sucesso.Should().BeTrue();
        (await AgendamentoAsync(a, c.DaAna)).Data.Should().Be(novoDia);
        (await avisos.DoDiaNaRecepcaoAsync(Hoje)).Should().BeEmpty();
        (await avisos.DoDiaNaRecepcaoAsync(novoDia)).Should().BeEmpty("o aviso de ontem não é chegada nem atraso de hoje");

        // No dia novo, 08:30: nada de "avisou" falso na recepção; o "Cheguei" e o "Vou me atrasar" voltam para o paciente.
        a.Relogio.Hoje = novoDia;
        var depois = a.Servico<IServicoDosAvisosDoPaciente>();
        (await depois.DoDiaNaRecepcaoAsync(novoDia)).Should().BeEmpty();
        var daAna = (await depois.ConsultasComAcoesAsync(c.Ana)).Single(x => x.AgendamentoId == c.DaAna);
        (daAna.ChegadaAvisadaEm, daAna.PodeAvisarChegada, daAna.PodeAvisarAtraso).Should().Be(((DateTimeOffset?)null, true, true));
        var daBruna = (await depois.ConsultasComAcoesAsync(c.Bruna)).Single(x => x.AgendamentoId == c.DaBruna);
        (daBruna.AtrasoAvisado, daBruna.PodeAvisarAtraso).Should().Be(((int?)null, true));

        var r = await depois.AvisarChegadaAsync(c.Ana, c.DaAna);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await depois.AvisarAtrasoAsync(c.Bruna, c.DaBruna, 20)).Sucesso.Should().BeTrue("os mesmos 20 min de ontem são aviso novo hoje");
        var naRecepcao = await depois.DoDiaNaRecepcaoAsync(novoDia);
        naRecepcao.Should().HaveCount(2);
        naRecepcao.Single(x => x.AgendamentoId == c.DaAna).ChegadaAvisadaEm.Should().Be(a.Relogio.Agora);
        naRecepcao.Single(x => x.AgendamentoId == c.DaBruna).AtrasoEmMinutos.Should().Be(20);
        (await a.Banco().Set<AvisoDoPaciente>().CountAsync()).Should().Be(2, "a mesma linha por agendamento, regravada");
    }

    [FatoComBanco]
    public async Task Atraso_repetido_nao_audita_de_novo_e_a_quarta_troca_e_recusada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var avisos = a.Servico<IServicoDosAvisosDoPaciente>();
        a.Relogio.Hora = new TimeOnly(7, 30);
        Task<int> TrilhaAsync() => a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.EntidadeId == c.DaAna && x.Acao == "portal.aviso-de-atraso");

        (await avisos.AvisarAtrasoAsync(c.Ana, c.DaAna, 10)).Sucesso.Should().BeTrue();
        a.Relogio.Hora = new TimeOnly(7, 40);
        (await avisos.AvisarAtrasoAsync(c.Ana, c.DaAna, 10)).Sucesso.Should().BeTrue("repetir os mesmos minutos não é erro");
        (await TrilhaAsync()).Should().Be(1, "os mesmos minutos não auditam de novo");
        (await a.Banco().Set<AvisoDoPaciente>().SingleAsync()).AtrasoAvisadoEm!.Value.ToOffset(TimeSpan.FromHours(-3)).TimeOfDay.Should().Be(new TimeSpan(7, 30, 0));

        foreach (var minutos in new[] { 20, 30, 10 }) (await avisos.AvisarAtrasoAsync(c.Ana, c.DaAna, minutos)).Sucesso.Should().BeTrue();
        var quarta = await avisos.AvisarAtrasoAsync(c.Ana, c.DaAna, 20);
        quarta.Sucesso.Should().BeFalse();
        quarta.Mensagem.Should().Be(RegrasDoAvisoDoPaciente.FraseMuitasTrocas);
        (await TrilhaAsync()).Should().Be(4, "o primeiro aviso e as três trocas");
        (await a.Banco().Set<AvisoDoPaciente>().SingleAsync()).AtrasoEmMinutos.Should().Be(10);
    }

    [FatoComBanco]
    public async Task Cada_recurso_desligado_tira_o_que_e_dele_no_portal_e_na_recepcao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoAcesso.ConfigurarRecursos, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.RegistrarChegada]);
        var ambiente = a.Servico<AmbienteDosRecursos>().Nome;
        async Task DesligarAsync(string chave) =>
            (await a.Servico<IAdministracaoDeRecursos>().MudarAsync(new MudancaPedida(chave, EscopoDoRecurso.Ambiente, ambiente, false, "Teste"))).Sucesso.Should().BeTrue();

        // Tudo ligado, 08:35: a Bruna avisou atraso; a Ana teve a chegada registrada e vê a vez.
        a.Relogio.Hora = new TimeOnly(8, 35);
        var ligado = a.Servico<IServicoDosAvisosDoPaciente>();
        (await ligado.AvisarAtrasoAsync(c.Bruna, c.DaBruna, 20)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(c.DaAna, new ConferenciaDaChegada("(11) 90000-0003", null, null))).Sucesso.Should().BeTrue();
        (await ligado.ConsultasComAcoesAsync(c.Ana)).Single(x => x.AgendamentoId == c.DaAna).Vez.Should().NotBeNull();
        (await ligado.DoDiaNaRecepcaoAsync(Hoje)).Should().ContainSingle(x => x.AgendamentoId == c.DaBruna && x.AtrasoEmMinutos == 20);

        // "Sua vez" desligado: a vez some (e só ela).
        await DesligarAsync(RecursosDoPortalChegada.SuaVez);
        var semVez = a.Servico<IServicoDosAvisosDoPaciente>();
        (await semVez.ConsultasComAcoesAsync(c.Ana)).Should().OnlyContain(x => x.Vez == null).And.NotContain(x => x.AgendamentoId == c.DaAna, "sem a vez, não há o que mostrar de quem já chegou");
        (await semVez.ConsultasComAcoesAsync(c.Bruna)).Single(x => x.AgendamentoId == c.DaBruna).AtrasoAvisado.Should().Be(20);

        // "Confirmar e atraso" desligado: os dois recusam, os botões e o selo do atraso somem; o "Cheguei" continua.
        await DesligarAsync(RecursosDoPortalChegada.ConfirmarEAtraso);
        var semAtraso = a.Servico<IServicoDosAvisosDoPaciente>();
        (await semAtraso.AvisarAtrasoAsync(c.Bruna, c.DaBruna, 30)).Mensagem.Should().Be(ServicoDosAvisosDoPaciente.FraseDesligado);
        (await semAtraso.ConfirmarPresencaAsync(c.Ana, c.DaAnaAmanha)).Mensagem.Should().Be(ServicoDosAvisosDoPaciente.FraseDesligado);
        (await AgendamentoAsync(a, c.DaAnaAmanha)).Situacao.Should().Be(SituacaoDoAgendamento.Agendado);
        var daBruna = (await semAtraso.ConsultasComAcoesAsync(c.Bruna)).Single(x => x.AgendamentoId == c.DaBruna);
        (daBruna.PodeAvisarChegada, daBruna.PodeAvisarAtraso, daBruna.PodeConfirmar, daBruna.AtrasoAvisado).Should().Be((true, false, false, (int?)null));
        (await semAtraso.DoDiaNaRecepcaoAsync(Hoje)).Should().BeEmpty("o selo do atraso some da recepção");
        (await semAtraso.AvisarChegadaAsync(c.Bruna, c.DaBruna)).Sucesso.Should().BeTrue();
        (await semAtraso.DoDiaNaRecepcaoAsync(Hoje)).Should().ContainSingle(x => x.AgendamentoId == c.DaBruna && x.ChegadaAvisadaEm != null);

        // Os três desligados: nada no portal, nada na recepção.
        await DesligarAsync(RecursosDoPortalChegada.Cheguei);
        var semNada = a.Servico<IServicoDosAvisosDoPaciente>();
        (await semNada.DoDiaNaRecepcaoAsync(Hoje)).Should().BeEmpty();
        (await semNada.ConsultasComAcoesAsync(c.Bruna)).Should().BeEmpty();
        (await semNada.ConsultasComAcoesAsync(c.Ana)).Should().BeEmpty();
    }
}
