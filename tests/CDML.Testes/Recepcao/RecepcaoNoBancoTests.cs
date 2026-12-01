using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// A recepção sobre o motor e um PostgreSQL de verdade (dados fictícios). Hoje é quinta, 12/11/2026, 10h; 20/11 é feriado no
/// calendário falso. A recepcionista entra só com as permissões da recepção: nenhuma do faturamento nem do financeiro.
/// </summary>
public class RecepcaoNoBancoTests
{
    private const string Consulta = "10101012";
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Amanha = new(2026, 11, 13);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar,
        PermissoesDaRecepcao.RegistrarChegada, PermissoesDaRecepcao.ConfigurarAgenda,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Convenio, Guid Profissional, Guid Paciente);

    /// <summary>Um CPF fictício válido, com os dígitos verificadores calculados (nunca um número visto em outro lugar).</summary>
    internal static string Cpf(string noveDigitos)
    {
        var d = noveDigitos.Select(c => c - '0').ToList();
        for (var n = 9; n <= 10; n++)
        {
            var soma = Enumerable.Range(0, n).Sum(i => d[i] * (n + 1 - i));
            var resto = soma % 11;
            d.Add(resto < 2 ? 0 : 11 - resto);
        }

        return string.Concat(d);
    }

    private static DadosDoPaciente Paciente(string nome, DateOnly? nascimento = null, string? cpf = null, string? telefone = "(11) 90000-0001", bool confirmar = false) =>
        new(nome, null, nascimento ?? new DateOnly(1980, 3, 14), cpf, SexoDoPaciente.Feminino, telefone, null, null, null, false, false, false, null,
            null, null, null, null, "Prefere manhã", confirmar);

    private static async Task<Cenario> CenarioAsync(string? procedimento = Consulta)
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var contraparte = await a.ContraparteAsync("Convênio Alfa Saúde", TipoDeContraparte.Convenio);
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "123456", await a.CategoriaAsync("1.03")))).Valor;
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Agenda", "CRM", "654321", "SP", "225125", "Clínica geral"));
        prof.Sucesso.Should().BeTrue(prof.Mensagem);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), new TimeOnly(12, 0), new TimeOnly(13, 0))).ToList();
        var grade = await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof.Valor, 30, turnos, procedimento, null));
        grade.Sucesso.Should().BeTrue(grade.Mensagem);
        // v91: a grade fica no banco sem uso para os horários (guarda o código da consulta); quem decide os livres é o horário da clínica.
        await HorarioDaClinicaDeTeste.DefinirAsync(a, HorarioDaClinicaDeTeste.SegASex, 8, 17);
        var paciente = await a.Servico<IServicoDePacientes>().CadastrarAsync(Paciente("Paciente Exemplo Agenda", cpf: Cpf("418237465")));
        paciente.Sucesso.Should().BeTrue(paciente.Mensagem);
        return new Cenario(a, convenio, prof.Valor, paciente.Valor);
    }

    [FatoComBanco]
    public async Task Cadastro_recusa_com_todos_os_campos_errados_de_uma_vez()
    {
        // B8 da v13: nascimento no futuro, CPF inválido, e-mail e telefone errados voltam juntos, cada um no seu campo.
        var c = await CenarioAsync();
        await using var a = c.A;
        var dados = Paciente("Pessoa Exemplo Quatro Erros", new DateOnly(2090, 1, 1), "111.111.111-11", "1") with { Email = "nao-e-email" };
        var r = await a.Servico<IServicoDePacientes>().CadastrarAsync(dados);
        r.Sucesso.Should().BeFalse();
        r.Erros.Select(e => e.Campo).Should().BeEquivalentTo(["cpf", "email", "telefone", "dataDeNascimento"]);
        r.Erros.Should().NotContain(e => e.Campo == "responsavelNome", "2090 é erro de ano, não menor de idade");

        var tela = new CDML.Web.Ligacoes.PacientesSobreOMotor(a.Servico<IServicoDePacientes>(), a.Servico<IServicoDeMescla>());
        var naTela = await tela.SalvarAsync(null, dados);
        naTela.Erros.Keys.Should().BeEquivalentTo(["Cpf", "Email", "Telefone", "Nascimento"]);
        naTela.Mensagem.Should().Be("Nada foi gravado. Corrija os campos marcados.");

        var umSo = await a.Servico<IServicoDePacientes>().CadastrarAsync(Paciente("Pessoa Exemplo Um Erro", cpf: "111.111.111-11"));
        (umSo.Campo, umSo.Erros.Count).Should().Be(("cpf", 0), "um erro só segue o caminho de sempre");
    }

    [FatoComBanco]
    public async Task Nome_vazio_volta_junto_com_os_outros_erros_e_nada_grava()
    {
        // D036 (dossiê 6): antes, a tela parava no nome vazio e o e-mail errado só aparecia depois que o nome estava certo.
        var c = await CenarioAsync();
        await using var a = c.A;
        var tela = new CDML.Web.Ligacoes.PacientesSobreOMotor(a.Servico<IServicoDePacientes>(), a.Servico<IServicoDeMescla>());
        var juntos = await tela.SalvarAsync(null, Paciente(string.Empty) with { Email = "teste@" });
        juntos.Ok.Should().BeFalse();
        juntos.Erros.Keys.Should().BeEquivalentTo(["Nome", "Email"]);
        juntos.Erro("Nome").Should().Be("Informe o nome completo, como no documento.");
        juntos.Mensagem.Should().Be("Nada foi gravado. Corrija os campos marcados.");

        var soONome = await tela.SalvarAsync(null, Paciente("  "));
        (soONome.Ok, soONome.Erro("Nome")).Should().Be((false, "Informe o nome completo, como no documento."));
    }

    [FatoComBanco]
    public async Task Busca_pelo_nome_acha_com_ou_sem_acento()
    {
        // R6 (Bot Recepção, 19/11): a recepção digita "Joao" e "Antonio" sem acento.
        var c = await CenarioAsync();
        await using var a = c.A;
        var pacientes = a.Servico<IServicoDePacientes>();
        var cadastro = await pacientes.CadastrarAsync(Paciente("João Antônio Fictício Ação", cpf: Cpf("135792468")));
        cadastro.Sucesso.Should().BeTrue(cadastro.Mensagem);

        (await pacientes.BuscarAsync("joao antonio")).Should().ContainSingle(p => p.PacienteId == cadastro.Valor);
        (await pacientes.BuscarAsync("JOÃO")).Should().ContainSingle(p => p.PacienteId == cadastro.Valor);
        (await pacientes.BuscarAsync("acao")).Should().ContainSingle(p => p.PacienteId == cadastro.Valor, "o ç e o ã também");
        (await pacientes.BuscarAsync("Joaozinho")).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Cadastro_usa_a_mesma_pessoa_do_financeiro_recusa_cpf_repetido_e_avisa_homonimo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var pacientes = a.Servico<IServicoDePacientes>();

        var repetido = await pacientes.CadastrarAsync(Paciente("Outra Pessoa Exemplo", cpf: Cpf("418237465")));
        (repetido.Sucesso, repetido.Campo).Should().Be((false, "cpf"));
        repetido.Mensagem.Should().Contain("Paciente Exemplo Agenda");

        var homonimo = await pacientes.CadastrarAsync(Paciente("paciente exemplo agenda"));
        (homonimo.Sucesso, homonimo.Campo).Should().Be((false, "homonimo"));
        homonimo.Mensagem.Should().StartWith("Já há Paciente Exemplo Agenda, com nascimento em 14/03/1980");
        (await pacientes.CadastrarAsync(Paciente("paciente exemplo agenda", confirmar: true))).Sucesso.Should().BeTrue("a recepção confirmou que é outra pessoa");

        // A contraparte que nasceu no financeiro aparece na busca (ficha incompleta) e ganha a ficha ao ser alterada.
        a.Usuario.EntrarComoGestor();
        var doFinanceiro = await a.ContraparteAsync("Paciente Do Financeiro");
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var achado = (await pacientes.BuscarAsync("do finan")).Single();
        (achado.PacienteId, achado.FichaIncompleta).Should().Be((doFinanceiro, true));
        (await pacientes.AlterarAsync(doFinanceiro, Paciente("Paciente Do Financeiro", new DateOnly(1990, 1, 2)))).Sucesso.Should().BeTrue();
        (await pacientes.BuscarAsync("02/01/1990")).Single().FichaIncompleta.Should().BeFalse();
        (await a.Banco().Set<Contraparte>().CountAsync(x => x.Nome == "Paciente Do Financeiro")).Should().Be(1, "não duplica a pessoa");

        (await pacientes.BuscarAsync(Cpf("418237465")[..6])).Single().Nome.Should().Be("Paciente Exemplo Agenda");
        (await pacientes.BuscarAsync("90000-0001")).Should().HaveCount(3, "busca pelos números do telefone");
        (await pacientes.IncluirCarteirinhaAsync(c.Paciente, c.Convenio, "ALFA-778899", new DateOnly(2027, 6, 30))).Sucesso.Should().BeTrue();
        (await pacientes.BuscarAsync("alfa-7788")).Single().Convenios.Should().Be("Convênio Alfa Saúde");

        var ficha = (await pacientes.ObterAsync(c.Paciente))!;
        ficha.Carteirinhas.Single().Numero.Should().Be("ALFA-778899");
        ficha.Dados.ObservacaoAdministrativa.Should().Be("Prefere manhã");
        (await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.Acao == "paciente.cadastrado").Select(r => r.UsuarioNome).FirstAsync()).Should().Be("Joana Recepção");

        a.Usuario.Entrar("Profissional Exemplo", [PermissoesDaRecepcao.VerPropriaAgenda]);
        (await pacientes.CadastrarAsync(Paciente("Sem Permissão Exemplo"))).Sucesso.Should().BeFalse();
        var semVer = () => pacientes.BuscarAsync("x");
        await semVer.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [FatoComBanco]
    public async Task Marcar_respeita_grade_conflito_passado_feriado_e_bloqueio_e_cancelar_guarda_o_motivo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var agenda = a.Servico<IServicoDaAgenda>();
        DadosDoAgendamento Pedido(DateOnly data, int hora, int minuto = 0, bool encaixe = false, Guid? convenio = null) =>
            new(c.Paciente, c.Profissional, data, new TimeOnly(hora, minuto), TipoDeAgendamento.Consulta, convenio, encaixe);

        var marcado = await agenda.MarcarAsync(Pedido(Amanha, 9, convenio: c.Convenio));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        marcado.Valor!.Avisos.Should().ContainSingle().Which.Should().StartWith("O paciente não tem carteirinha", "convênio sem carteirinha avisa, não impede");

        (await agenda.MarcarAsync(Pedido(Amanha, 9))).Mensagem.Should().StartWith("Já há um paciente às 09:00");
        (await agenda.MarcarAsync(Pedido(Amanha, 9, encaixe: true))).Sucesso.Should().BeTrue("encaixe vai por cima, marcado como encaixe");
        (await agenda.MarcarAsync(Pedido(Hoje, 9))).Mensagem.Should().StartWith("Este horário já passou");
        (await agenda.MarcarAsync(Pedido(new DateOnly(2026, 11, 20), 9))).Mensagem.Should().Contain("é feriado");
        (await agenda.MarcarAsync(Pedido(Amanha, 17, 0))).Mensagem.Should().StartWith("Fora do horário da clínica");
        (await agenda.MarcarAsync(Pedido(Amanha, 18, encaixe: true))).Sucesso.Should().BeTrue();

        var ferias = await agenda.BloquearAsync(new DadosDoBloqueio(c.Profissional, new DateOnly(2026, 11, 23), new DateOnly(2026, 11, 27), null, null, "Férias"));
        ferias.Sucesso.Should().BeTrue(ferias.Mensagem);
        (await agenda.MarcarAsync(Pedido(new DateOnly(2026, 11, 24), 9))).Mensagem.Should().StartWith("Agenda bloqueada neste horário (Férias)");

        var consultas = a.Servico<IConsultasDaRecepcao>();
        var livres = await consultas.HorariosLivresAsync(c.Profissional, Amanha);
        livres.Should().NotContain(new TimeOnly(9, 0)).And.Contain(new TimeOnly(9, 30));

        (await agenda.CancelarAsync(marcado.Valor.AgendamentoId, "")).Campo.Should().Be("motivo");
        (await agenda.CancelarAsync(marcado.Valor.AgendamentoId, "O paciente pediu")).Sucesso.Should().BeTrue();
        var cancelado = (await consultas.AgendamentoAsync(marcado.Valor.AgendamentoId))!;
        (cancelado.Situacao, cancelado.MotivoDoCancelamento, cancelado.CanceladoPor).Should().Be((SituacaoDoAgendamento.Cancelado, "O paciente pediu", "Joana Recepção"));
        (await a.Banco().Set<Agendamento>().CountAsync()).Should().Be(3, "cancelar não apaga");

        var remarcar = await agenda.MarcarAsync(Pedido(Amanha, 10));
        (await agenda.RemarcarAsync(remarcar.Valor!.AgendamentoId, Amanha, new TimeOnly(18, 0), false)).Mensagem.Should().StartWith("Fora do horário da clínica");
        (await agenda.RemarcarAsync(remarcar.Valor.AgendamentoId, new DateOnly(2026, 11, 16), new TimeOnly(14, 0), false)).Sucesso.Should().BeTrue();
        (await consultas.AgendamentoAsync(remarcar.Valor.AgendamentoId))!.Remarcacoes.Should().Be(1);

        var dia = await consultas.DiaAsync(Amanha);
        var coluna = dia.Profissionais.Single();
        coluna.Horarios.Should().Contain(h => h.Inicio == new TimeOnly(9, 0) && h.Agendamentos.Count == 1 && h.Agendamentos[0].Encaixe, "o cancelado sai; o encaixe fica");
        coluna.Horarios.Should().Contain(h => h.Inicio == new TimeOnly(18, 0) && !h.Livre, "o encaixe fora da grade aparece na coluna");
        (await consultas.SemanaAsync(c.Profissional, new DateOnly(2026, 11, 23)))!.Dias.Take(5).Should().OnlyContain(d => d.Bloqueio == "Férias");
    }

    [FatoComBanco]
    public async Task Atendido_de_convenio_cria_o_rascunho_da_guia_no_mesmo_salvamento_sem_a_recepcao_ver_valor()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.EntrarComoGestor();
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(c.Convenio, Consulta, "Consulta em consultório", 150m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        (await a.Servico<IServicoDePacientes>().IncluirCarteirinhaAsync(c.Paciente, c.Convenio, "ALFA-001", new DateOnly(2027, 6, 30))).Sucesso.Should().BeTrue();
        var marcado = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(14, 0), TipoDeAgendamento.Retorno, c.Convenio))).Valor!;
        marcado.Avisos.Should().BeEmpty();

        var atendimento = a.Servico<IServicoDoAtendimento>();
        (await atendimento.RegistrarChegadaAsync(marcado.AgendamentoId, new ConferenciaDaChegada("(11) 98888-0002", "ALFA-001", new DateOnly(2027, 6, 30)))).Sucesso.Should().BeTrue();
        (await atendimento.IniciarAtendimentoAsync(marcado.AgendamentoId)).Sucesso.Should().BeTrue();
        var concluido = await atendimento.MarcarAtendidoAsync(marcado.AgendamentoId);
        concluido.Sucesso.Should().BeTrue(concluido.Mensagem);
        concluido.Valor.Should().Be(new AtendimentoConcluido(GuiaDoAtendimento.Enviada, null));

        var banco = a.Banco();
        var ag = await banco.Set<Agendamento>().SingleAsync();
        var guia = await banco.Set<Guia>().Include(g => g.Itens).SingleAsync();
        ag.GuiaId.Should().Be(guia.Id);
        (guia.Situacao, guia.PacienteId, guia.ConvenioId, guia.Carteirinha, guia.DataDoAtendimento, guia.Tipo, guia.TipoDeConsulta, guia.ProfissionalNome, guia.Conselho)
            .Should().Be((SituacaoDaGuia.Rascunho, c.Paciente, c.Convenio, "ALFA-001", Hoje, TipoDeGuia.Consulta, TipoDeConsulta.Retorno, "Dra. Exemplo Agenda", "CRM"));
        guia.Itens.Single().CodigoTuss.Should().Be(Consulta);
        guia.CriadaPorNome.Should().Be("Joana Recepção", "quem assina é quem fez login");
        (await banco.Set<RegistroDeAuditoria>().Where(r => r.Acao == "guia.criada").Select(r => r.Resumo).SingleAsync()).Should().Contain("pela recepção");
        (await banco.Set<Contraparte>().Where(x => x.Id == c.Paciente).Select(x => x.Telefone).SingleAsync()).Should().Be("(11) 98888-0002", "o telefone conferido entra na chegada");

        var naTela = (await a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje)).Itens.Single();
        (naTela.Guia, naTela.Passos).Should().Be((GuiaDoAtendimento.Enviada, 4));
        (await atendimento.MarcarAtendidoAsync(marcado.AgendamentoId)).Mensagem.Should().Be("Este atendimento já foi marcado como atendido.");
        (await banco.Set<Guia>().CountAsync()).Should().Be(1, "duplo clique não cria duas guias");
    }

    [FatoComBanco]
    public async Task Guia_que_nao_nasce_deixa_o_atendimento_atendido_e_pendente_para_o_faturamento()
    {
        var c = await CenarioAsync(procedimento: null);
        await using var a = c.A;
        var marcado = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(14, 0), TipoDeAgendamento.Consulta, c.Convenio))).Valor!;
        var atendimento = a.Servico<IServicoDoAtendimento>();
        (await atendimento.RegistrarChegadaAsync(marcado.AgendamentoId, new ConferenciaDaChegada("(11) 90000-0001", null, null))).Sucesso.Should().BeTrue();
        var r = await atendimento.MarcarAtendidoAsync(marcado.AgendamentoId);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Guia.Should().Be(GuiaDoAtendimento.Pendente);
        r.Valor.MotivoDaGuiaPendente.Should().Contain("não tem o código do procedimento");
        var banco = a.Banco();
        (await banco.Set<Agendamento>().SingleAsync()).Situacao.Should().Be(SituacaoDoAgendamento.Atendido, "o atendimento não some");
        (await banco.Set<Guia>().CountAsync()).Should().Be(0);

        (await atendimento.CriarGuiaPendenteAsync(marcado.AgendamentoId)).Sucesso.Should().BeFalse("a recepção não lança guia");
        var consultas = a.Servico<IConsultasDaRecepcao>();
        (await consultas.AvisosAsync()).AtendimentosSemGuia.Should().Be(0, "a recepção não vê o aviso do faturamento");

        a.Usuario.EntrarComoQuemSoFatura();
        (await consultas.AvisosAsync()).AtendimentosSemGuia.Should().Be(1);
        var pendente = (await consultas.AtendimentosSemGuiaAsync()).Single();
        (pendente.Paciente, pendente.Convenio).Should().Be(("Paciente Exemplo Agenda", "Convênio Alfa Saúde"));

        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(c.Profissional, 30, turnos, Consulta, null))).Sucesso.Should().BeTrue();
        a.Usuario.EntrarComoQuemSoFatura();
        var deNovo = await a.Servico<IServicoDoAtendimento>().CriarGuiaPendenteAsync(marcado.AgendamentoId);
        deNovo.Sucesso.Should().BeTrue(deNovo.Mensagem);
        deNovo.Valor!.Guia.Should().Be(GuiaDoAtendimento.Enviada);
        (await a.Banco().Set<Guia>().CountAsync()).Should().Be(1);
        (await consultas.AtendimentosSemGuiaAsync()).Should().BeEmpty();
    }

    // Dono, 24/11/2026: Usuários e acessos › Convidar pessoa › "profissional novo": cadastra e liga num salvamento só, no banco.
    [FatoComBanco]
    public async Task Convite_cadastra_o_profissional_novo_e_liga_o_usuario_sem_grade()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var banco = a.Banco();
        var perfil = new Perfil("Profissional convite", false, PerfilDePartida.Profissional, [PermissoesDaRecepcao.VerPropriaAgenda]);
        var usuario = new Usuario("Dra. Lia Exemplo", "lia@clinica.exemplo", perfil.Id, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        banco.Add(perfil);
        banco.Add(usuario);
        await banco.SaveChangesAsync();
        a.Usuario.Entrar("Dona Master", [.. DaRecepcao, CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar]);

        var r = await a.Servico<IServicoDaAgenda>().CadastrarProfissionalComUsuarioAsync(new DadosDoProfissional("Dra. Lia Exemplo", "CRM", "998877", "RJ", "225125"), usuario.Id);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var lista = await a.Servico<IConsultasDaRecepcao>().ProfissionaisAsync();
        var lia = lista.Single(p => p.ProfissionalId == r.Valor);
        lia.UsuarioId.Should().Be(usuario.Id);
        lia.Configurada.Should().BeTrue("v91: sem grade própria, todo profissional segue o horário da clínica");
        (await a.Servico<IServicoDaAgenda>().CadastrarProfissionalComUsuarioAsync(new DadosDoProfissional("Dra. Lia Exemplo", "CRM", "998877", "RJ", "225125"), usuario.Id))
            .Sucesso.Should().BeFalse("registro único no conselho");

        // v91: a agenda só com a ligação segue o horário da clínica (seg–sex 08–17 neste cenário): a semana dela tem livres.
        var segunda = Hoje.AddDays(((int)DayOfWeek.Monday - (int)Hoje.DayOfWeek + 7) % 7 + 7);
        var semana = await a.Servico<IConsultasDaAgenda>().GradeDaSemanaAsync(r.Valor, segunda);
        semana.Should().NotBeNull();
        semana!.Colunas.Should().HaveCount(5).And.OnlyContain(c => c.TemGrade && c.Livres.Count > 0);
    }

    [FatoComBanco]
    public async Task Minha_agenda_mostra_so_o_profissional_ligado_ao_usuario_e_a_declaracao_nao_tem_dado_clinico()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var banco = a.Banco();
        var perfil = new Perfil("Profissional teste", false, PerfilDePartida.Profissional, [PermissoesDaRecepcao.VerPropriaAgenda]);
        var usuario = new Usuario("Dra. Exemplo Agenda", "dra@clinica.exemplo", perfil.Id, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        banco.Add(perfil);
        banco.Add(usuario);
        await banco.SaveChangesAsync();
        a.Usuario.EntrarComoGestor();
        var outro = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dr. Outro Exemplo", "CRM", "111222", "SP", "225125"))).Valor;
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);

        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        // Ligar o usuário ao profissional é do Master (decisão do dono, 19/11).
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar, async () => { (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(c.Profissional, 30, turnos, Consulta, usuario.Id))).Sucesso.Should().BeTrue(); });
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(outro, 30, turnos, Consulta, usuario.Id))).Campo.Should().Be("usuario", "um usuário é um profissional só");
        var meu = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(14, 0), TipoDeAgendamento.Consulta, null))).Valor!;
        (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, outro, Hoje, new TimeOnly(15, 0), TipoDeAgendamento.Consulta, null, Encaixe: true))).Sucesso.Should().BeTrue("o outro não tem grade: encaixe");
        (await a.Servico<IServicoDoAtendimento>().EmitirDeclaracaoAsync(meu.AgendamentoId)).Mensagem.Should().StartWith("A declaração de comparecimento é de quem veio");
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(meu.AgendamentoId, new ConferenciaDaChegada(null, null, null))).Sucesso.Should().BeTrue();
        var declaracao = await a.Servico<IServicoDoAtendimento>().EmitirDeclaracaoAsync(meu.AgendamentoId);
        declaracao.Sucesso.Should().BeTrue(declaracao.Mensagem);
        (declaracao.Valor!.Paciente, declaracao.Valor.Data, declaracao.Valor.Chegada, declaracao.Valor.EmitidaPor).Should().Be(("Paciente Exemplo Agenda", Hoje, new TimeOnly(10, 0), "Joana Recepção"));
        typeof(DeclaracaoDeComparecimento).GetProperties().Select(p => p.Name).Should().NotContain(["Profissional", "Tipo", "Convenio", "Procedimento"], "sem nenhum dado clínico");

        a.Usuario.Entrar("Dra. Exemplo Agenda", [PermissoesDaRecepcao.VerPropriaAgenda], usuario.Id);
        var minha = await a.Servico<IConsultasDaRecepcao>().MinhaAgendaAsync(Hoje);
        (minha.Ligado, minha.Profissional).Should().Be((true, "Dra. Exemplo Agenda"));
        minha.Dias[0].Agendamentos.Should().ContainSingle().Which.Situacao.Should().Be(SituacaoDoAgendamento.Chegou, "ela vê quem chegou, e só o dela");
        var semVer = () => a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje);
        await semVer.Should().ThrowAsync<UnauthorizedAccessException>("o profissional não vê a recepção");

        a.Usuario.Entrar("Outro Profissional", [PermissoesDaRecepcao.VerPropriaAgenda]);
        (await a.Servico<IConsultasDaRecepcao>().MinhaAgendaAsync(Hoje)).Ligado.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Agenda_impressa_a_recepcao_imprime_qualquer_uma_e_o_profissional_so_a_propria_sem_o_pagamento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var banco = a.Banco();
        var perfil = new Perfil("Profissional teste", false, PerfilDePartida.Profissional, [PermissoesDaRecepcao.VerPropriaAgenda]);
        var usuario = new Usuario("Dra. Exemplo Agenda", "dra@clinica.exemplo", perfil.Id, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        banco.Add(perfil);
        banco.Add(usuario);
        await banco.SaveChangesAsync();
        a.Usuario.EntrarComoGestor();
        var outro = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dr. Outro Exemplo", "CRM", "111222", "SP", "225125"))).Valor;
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar, async () => { (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(c.Profissional, 30, turnos, Consulta, usuario.Id))).Sucesso.Should().BeTrue(); });
        (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(14, 0), TipoDeAgendamento.Consulta, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, outro, Hoje, new TimeOnly(17, 30), TipoDeAgendamento.Consulta, null, Encaixe: true))).Sucesso.Should().BeTrue();   // v98: fora do horário (17:30), para continuar encaixe
        var consultas = a.Servico<IConsultasDaAgenda>();

        // A recepção: o dia de todos, um profissional por página, com o livre e a situação do pagamento do particular.
        var todos = (await consultas.FolhaDaAgendaAsync(new PedidoDaFolhaDaAgenda(Hoje, false, null)))!;
        todos.ComPagamento.Should().BeTrue();
        todos.Paginas.Select(p => p.ProfissionalId).Should().Contain([c.Profissional, outro]);
        var dela = todos.Paginas.Single(p => p.ProfissionalId == c.Profissional).Dias.Single();
        dela.Linhas.Select(l => l.Inicio).Should().BeInAscendingOrder();
        dela.Linhas.Should().Contain(l => l.Tipo == TipoDeLinhaDaFolha.Livre, "o livre vai ao papel, para anotar o encaixe à mão");
        var linha = dela.Linhas.Single(l => l.Tipo == TipoDeLinhaDaFolha.Horario);
        (linha.Inicio, linha.Paciente, linha.Convenio, linha.Situacao).Should().Be((new TimeOnly(14, 0), "Paciente Exemplo Agenda", "Particular", "A confirmar · a receber"));
        todos.Paginas.Single(p => p.ProfissionalId == outro).Dias.Single().Linhas.Single(l => l.Tipo == TipoDeLinhaDaFolha.Horario).Encaixe.Should().BeTrue();

        // A semana: um bloco por dia em que atende (segunda a sexta).
        var segunda = Hoje.AddDays(-(((int)Hoje.DayOfWeek + 6) % 7));
        var semana = (await consultas.FolhaDaAgendaAsync(new PedidoDaFolhaDaAgenda(segunda, true, c.Profissional)))!;
        (semana.Semana, semana.Fim).Should().Be((true, segunda.AddDays(6)));
        semana.Paginas.Single().Dias.Select(d => d.Data).Should().Equal(Enumerable.Range(0, 5).Select(segunda.AddDays));
        (await consultas.FolhaDaAgendaAsync(new PedidoDaFolhaDaAgenda(segunda, true, null))).Should().BeNull("a semana é de um profissional");

        // O profissional: só a própria agenda (mesmo pedindo todos), sem o pagamento; a de outro não sai.
        a.Usuario.Entrar("Dra. Exemplo Agenda", [PermissoesDaRecepcao.VerPropriaAgenda], usuario.Id);
        var propria = (await consultas.FolhaDaAgendaAsync(new PedidoDaFolhaDaAgenda(Hoje, false, null)))!;
        propria.ComPagamento.Should().BeFalse();
        propria.Paginas.Should().ContainSingle().Which.ProfissionalId.Should().Be(c.Profissional);
        propria.Paginas[0].Dias.Single().Linhas.Single(l => l.Tipo == TipoDeLinhaDaFolha.Horario).Situacao.Should().Be("A confirmar");
        (await consultas.FolhaDaAgendaAsync(new PedidoDaFolhaDaAgenda(Hoje, false, outro))).Should().BeNull();
        a.Usuario.Entrar("Outro Profissional", [PermissoesDaRecepcao.VerPropriaAgenda]);
        (await consultas.FolhaDaAgendaAsync(new PedidoDaFolhaDaAgenda(Hoje, false, null))).Should().BeNull("sem profissional ligado, nada");
        a.Usuario.Entrar("Sem acesso", []);
        var semAcesso = () => consultas.FolhaDaAgendaAsync(new PedidoDaFolhaDaAgenda(Hoje, false, null));
        await semAcesso.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [FatoComBanco]
    public async Task Avisos_contam_amanha_sem_confirmar_e_carteirinha_vencida_de_quem_esta_agendado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var pacientes = a.Servico<IServicoDePacientes>();
        var carteirinha = (await pacientes.IncluirCarteirinhaAsync(c.Paciente, c.Convenio, "ALFA-002", new DateOnly(2026, 11, 14))).Valor;

        // Este teste é da carteirinha: duas consultas do mesmo convênio em 3 dias pediriam a trava de consulta (outro teste); aqui, sem trava.
        await a.Usuario.ComAsync(CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Configurar, async () =>
            (await a.Servico<IServicoDoAtendimentoSeguro>().DefinirRegrasDoConvenioAsync(c.Convenio, 0, null)).Sucesso.Should().BeTrue());
        var agenda = a.Servico<IServicoDaAgenda>();
        var primeiro = (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Amanha, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, c.Convenio))).Valor!;
        (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Amanha, new TimeOnly(9, 30), TipoDeAgendamento.Consulta, null))).Sucesso.Should().BeTrue();
        var vencida = await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, new DateOnly(2026, 11, 16), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, c.Convenio));
        vencida.Valor!.Avisos.Single().Should().StartWith("A carteirinha venceu em 14/11/2026");

        var avisos = await a.Servico<IConsultasDaRecepcao>().AvisosAsync();
        avisos.Should().Be(new AvisosDaRecepcao(Amanha, 2, 1, 0));
        (await agenda.ConfirmarAsync(primeiro.AgendamentoId)).Sucesso.Should().BeTrue();
        (await pacientes.AlterarCarteirinhaAsync(carteirinha, "ALFA-002", new DateOnly(2027, 11, 14))).Sucesso.Should().BeTrue();
        (await a.Servico<IConsultasDaRecepcao>().AvisosAsync()).Should().Be(new AvisosDaRecepcao(Amanha, 1, 0, 0));
    }

    /// <summary>
    /// v98 (pedido da cliente, 30/11/2026): o horário digitado só fica encaixe quando precisa. 09:15 vago vira horário normal; 09:15 por
    /// cima do paciente das 09:00 fica encaixe; no remarcar, a mesma regra. Encaixe antigo não é tocado (a regra só vale ao gravar).
    /// </summary>
    [FatoComBanco]
    public async Task Hora_digitada_so_fica_encaixe_quando_cai_sobre_outro_paciente()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar, async () =>
            (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(c.Profissional, 30, turnos, Consulta, null))).Sucesso.Should().BeTrue());
        var agenda = a.Servico<IServicoDaAgenda>();
        var dia = Hoje.AddDays(1);

        var vago = await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(9, 15), TipoDeAgendamento.Consulta, null, Encaixe: true));
        vago.Sucesso.Should().BeTrue();
        vago.Valor!.Encaixe.Should().BeFalse("09:15 vago dentro do expediente é horário normal");
        (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(10, 0), TipoDeAgendamento.Consulta, null))).Sucesso.Should().BeTrue();
        var porCima = await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(10, 15), TipoDeAgendamento.Consulta, null, Encaixe: true));
        porCima.Valor!.Encaixe.Should().BeTrue("10:15 cai dentro do paciente das 10:00");

        var remarcado = await agenda.RemarcarAsync(porCima.Valor.AgendamentoId, dia, new TimeOnly(11, 45), true);
        remarcado.Valor!.Encaixe.Should().BeFalse("remarcado para 11:45 vago: deixa de ser encaixe");
        (await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == vago.Valor.AgendamentoId)).Encaixe.Should().BeFalse();
    }

    /// <summary>v98-2: quem está no horário digitado, pelo nome (o aviso "Cai sobre … às 10:00: vai como encaixe").</summary>
    [FatoComBanco]
    public async Task O_conflito_da_hora_digitada_diz_quem_esta_ali()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar, async () =>
            (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(c.Profissional, 30, turnos, Consulta, null))).Sucesso.Should().BeTrue());
        var dia = Hoje.AddDays(1);
        (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(10, 0), TipoDeAgendamento.Consulta, null))).Sucesso.Should().BeTrue();
        var consultas = a.Servico<IConsultasDaAgenda>();

        var conflito = await consultas.ConflitoAsync(c.Profissional, dia, new TimeOnly(10, 15), 30);
        conflito.Should().NotBeNull("10:15 cai dentro do paciente das 10:00");
        conflito!.Motivo.Should().StartWith("Cai sobre ").And.EndWith(" às 10:00").And.NotContain("outro paciente", "o nome do paciente marcado");
        (await consultas.ConflitoAsync(c.Profissional, dia, new TimeOnly(9, 30), 30)).Should().BeNull("09:30–10:00 encosta no das 10:00, não cai sobre ele");
        (await consultas.ConflitoAsync(c.Profissional, dia, new TimeOnly(11, 15), 30)).Should().BeNull("vago");

        // A mesma regra do gravar (revisão da Qualidade do 47040b52): fora do horário da clínica, sem ninguém, também é encaixe.
        (await consultas.ConflitoAsync(c.Profissional, dia, new TimeOnly(17, 30), 30))!.Motivo.Should().Be("Fora do horário da clínica");
        // No remarcar, o próprio agendamento não conta.
        var das10 = (await consultas.ConflitoAsync(c.Profissional, dia, new TimeOnly(10, 0), 30))!;
        das10.Motivo.Should().EndWith(" às 10:00");
        var id = (await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.ProfissionalId == c.Profissional && x.Data == dia)).Id;
        (await consultas.ConflitoAsync(c.Profissional, dia, new TimeOnly(10, 15), 30, id)).Should().BeNull("remarcando o próprio, ele não se cruza consigo");
    }
}
