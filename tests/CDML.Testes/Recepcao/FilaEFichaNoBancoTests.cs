using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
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
/// A segunda volta da recepção sobre o motor e um PostgreSQL de verdade (dados fictícios): chamar o paciente e o painel da
/// sala de espera (LGPD), a chegada mais rápida (endereço, convênio, prioridade), a chegada sem horário, o pré-cadastro, a ficha
/// completa e a mescla de cadastros duplicados. Hoje é quinta, 12/11/2026, 10h.
/// </summary>
public class FilaEFichaNoBancoTests
{
    private const string Consulta = "10101012";
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.Chamar, PermissoesDaRecepcao.VerPainel,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Convenio, Guid Profissional, Guid Paciente, Guid Sala);

    private static DadosDoPaciente Ficha(string nome, DateOnly nascimento, string? cpf = null, string? endereco = null) =>
        new(nome, null, nascimento, cpf, SexoDoPaciente.Feminino, "(11) 90000-0001", null, null, endereco, false, false, false, null, null, null, null, null, null);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var contraparte = await a.ContraparteAsync("Convênio Beta Exemplo", TipoDeContraparte.Convenio);
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "654321", await a.CategoriaAsync("1.03")))).Valor;
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Fila", "CRM", "765432", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, Consulta, null))).Sucesso.Should().BeTrue();
        var paciente = await a.Servico<IServicoDePacientes>().CadastrarAsync(Ficha("Helena Exemplo Prado", new DateOnly(1950, 3, 14), RecepcaoNoBancoTests.Cpf("518237465"), "Rua Fictícia, 10"));
        paciente.Sucesso.Should().BeTrue(paciente.Mensagem);
        var sala = await a.Servico<IServicoDaFila>().CriarSalaAsync("Consultório 2");
        sala.Sucesso.Should().BeTrue(sala.Mensagem);
        return new Cenario(a, convenio, prof, paciente.Valor, sala.Valor);
    }

    [FatoComBanco]
    public async Task Chamar_vai_ao_painel_so_com_o_primeiro_nome_e_a_sala_e_o_profissional_chama_so_os_seus()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var fila = a.Servico<IServicoDaFila>();
        var marcado = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(14, 0), TipoDeAgendamento.Consulta, null))).Valor!;

        (await fila.ChamarAsync(marcado.AgendamentoId, c.Sala)).Mensagem.Should().StartWith("Só se chama quem já chegou");
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(marcado.AgendamentoId, new ConferenciaDaChegada(null, null, null))).Sucesso.Should().BeTrue();
        var semSala = await fila.ChamarAsync(marcado.AgendamentoId, null);
        (semSala.Sucesso, semSala.Campo).Should().Be((false, "sala"), "sem sala padrão, o Chamar pede a sala");

        (await fila.DefinirAtendimentoAsync(c.Profissional, false, c.Sala)).Sucesso.Should().BeTrue();
        var chamada = await fila.ChamarAsync(marcado.AgendamentoId, null);
        chamada.Sucesso.Should().BeTrue(chamada.Mensagem);
        chamada.Valor.Should().Be(new ChamadaFeita("Helena P.", "Consultório 2", 1));
        (await fila.ChamarAsync(marcado.AgendamentoId, c.Sala)).Valor!.Chamadas.Should().Be(2, "chamar de novo conta");

        var painel = await fila.PainelAsync();
        painel.Chamadas.Should().HaveCount(2).And.OnlyContain(x => x.Nome == "Helena P." && x.Sala == "Consultório 2");

        // Dono, 26/11/2026: a recepção vê na hora quem foi chamado (nome completo, sala, profissional) e se o particular está a receber.
        var recentes = await fila.ChamadasRecentesAsync();
        recentes.Should().HaveCount(2);
        (recentes[0].ChamadaPor, recentes[0].Paciente, recentes[0].Profissional, recentes[0].Sala, recentes[0].AReceber)
            .Should().Be(("Joana Recepção", "Helena Exemplo Prado", "Dra. Exemplo Fila", "Consultório 2", true));
        a.Relogio.Hoje.Should().Be(Hoje);
        var naTela = (await a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje)).Itens.Single();
        (naTela.Chamadas, naTela.Sala, naTela.ChamadoEm).Should().Be((2, "Consultório 2", a.Relogio.Agora));

        // A conta da TV vê só o painel; o profissional chama só os próprios pacientes.
        a.Usuario.Entrar("TV da sala de espera", [PermissoesDaRecepcao.VerPainel]);
        (await fila.PainelAsync()).Chamadas.Should().HaveCount(2);
        var semFila = () => a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje);
        await semFila.Should().ThrowAsync<UnauthorizedAccessException>();
        var semChamadas = () => fila.ChamadasRecentesAsync();
        await semChamadas.Should().ThrowAsync<UnauthorizedAccessException>("a TV não vê o nome completo de quem foi chamado");
        (await fila.ChamarAsync(marcado.AgendamentoId, c.Sala)).Sucesso.Should().BeFalse();

        var perfil = new Perfil("Profissional fila", false, PerfilDePartida.Profissional, [PermissoesDaRecepcao.VerPropriaAgenda, PermissoesDaRecepcao.Chamar]);
        var usuario = new Usuario("Dra. Exemplo Fila", "dra.fila@clinica.exemplo", perfil.Id, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var banco = a.Banco();
        banco.Add(perfil);
        banco.Add(usuario);
        await banco.SaveChangesAsync();
        a.Usuario.Entrar("Outro Profissional", [PermissoesDaRecepcao.VerPropriaAgenda, PermissoesDaRecepcao.Chamar], Guid.NewGuid());
        (await fila.ChamarAsync(marcado.AgendamentoId, null)).Mensagem.Should().Be("Você só chama os seus próprios pacientes.");
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        // Ligar o usuário ao profissional é do Master (decisão do dono, 19/11).
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar, async () => { (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(c.Profissional, 30, turnos, Consulta, usuario.Id))).Sucesso.Should().BeTrue(); });
        a.Usuario.Entrar("Dra. Exemplo Fila", [PermissoesDaRecepcao.VerPropriaAgenda, PermissoesDaRecepcao.Chamar], usuario.Id);
        (await fila.ChamarAsync(marcado.AgendamentoId, null)).Sucesso.Should().BeTrue("a profissional chama a própria paciente, para a sala padrão");
        (await a.Banco().Set<ChamadaDoPaciente>().CountAsync()).Should().Be(3);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "recepcao.chamada" && r.UsuarioNome == "Dra. Exemplo Fila")).Should().Be(1, "quem assina é quem fez login");
    }

    [FatoComBanco]
    public async Task Desfazer_a_chegada_por_engano_volta_o_horario_e_fica_na_trilha_e_depois_de_chamado_nao_desfaz()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var agenda = a.Servico<IServicoDaAgenda>();
        var atendimento = a.Servico<IServicoDoAtendimento>();
        var marcado = (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(14, 0), TipoDeAgendamento.Consulta, null))).Valor!;
        (await agenda.ConfirmarAsync(marcado.AgendamentoId)).Sucesso.Should().BeTrue();
        (await atendimento.RegistrarChegadaAsync(marcado.AgendamentoId, new ConferenciaDaChegada(null, null, null))).Sucesso.Should().BeTrue();

        var desfeita = await atendimento.DesfazerChegadaAsync(marcado.AgendamentoId);
        desfeita.Sucesso.Should().BeTrue(desfeita.Mensagem);
        var banco = a.Banco();
        var ag = await banco.Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == marcado.AgendamentoId);
        (ag.Situacao, ag.ChegouEm).Should().Be((SituacaoDoAgendamento.Confirmado, (DateTimeOffset?)null), "volta ao que era antes da chegada");
        var trilha = await banco.Set<RegistroDeAuditoria>().AsNoTracking().SingleAsync(r => r.Acao == "recepcao.chegada-desfeita");
        (trilha.UsuarioNome, trilha.EntidadeId).Should().Be(("Joana Recepção", marcado.AgendamentoId));
        trilha.Resumo.Should().Be("Chegada desfeita (registrada às 10:00 por Joana Recepção); o horário volta a confirmado");

        // Chegou de novo e foi chamado: a chegada fica.
        (await atendimento.RegistrarChegadaAsync(marcado.AgendamentoId, new ConferenciaDaChegada(null, null, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaFila>().ChamarAsync(marcado.AgendamentoId, c.Sala)).Sucesso.Should().BeTrue();
        var depoisDeChamado = await atendimento.DesfazerChegadaAsync(marcado.AgendamentoId);
        (depoisDeChamado.Sucesso, depoisDeChamado.Campo, depoisDeChamado.Mensagem).Should().Be((false, "situacao", "O paciente já foi chamado: a chegada fica."));

        a.Usuario.Entrar("Sem a chegada", [PermissoesDaRecepcao.Ver]);
        (await atendimento.DesfazerChegadaAsync(marcado.AgendamentoId)).Sucesso.Should().BeFalse("desfazer a chegada pede a mesma permissão de registrar a chegada");
    }

    [FatoComBanco]
    public async Task Chegada_confere_endereco_convenio_e_prioridade_num_salvamento_e_a_proxima_ja_vem_preenchida()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var agenda = a.Servico<IServicoDaAgenda>();
        var consultas = a.Servico<IConsultasDaRecepcao>();
        var atendimento = a.Servico<IServicoDoAtendimento>();
        var hoje = (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(14, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;

        var preparada = (await consultas.PrepararChegadaAsync(hoje))!;
        (preparada.Endereco, preparada.DataDeNascimento, preparada.FichaIncompleta).Should().Be(("Rua Fictícia, 10", new DateOnly(1950, 3, 14), false), "o sistema preenche o que sabe");

        var chegada = await atendimento.RegistrarChegadaAsync(hoje, new ConferenciaDaChegada("(11) 97777-0001", "BETA-1", new DateOnly(2027, 1, 31), "Rua Nova Fictícia, 20",
            CondicaoDePrioridade.PessoaComDeficiencia | CondicaoDePrioridade.Lactante, TrocarConvenio: true, ConvenioId: c.Convenio));
        chegada.Sucesso.Should().BeTrue(chegada.Mensagem);
        var banco = a.Banco();
        var ag = await banco.Set<Agendamento>().SingleAsync(x => x.Id == hoje);
        (ag.ConvenioId, ag.Prioridade).Should().Be((c.Convenio, CondicaoDePrioridade.PessoaComDeficiencia | CondicaoDePrioridade.Lactante), "o paciente avisou no balcão que vai pelo convênio");
        (await banco.Set<Contraparte>().Where(x => x.Id == c.Paciente).Select(x => x.Endereco).SingleAsync()).Should().Be("Rua Nova Fictícia, 20");
        (await banco.Set<CarteirinhaDoPaciente>().SingleAsync()).Numero.Should().Be("BETA-1");
        (await banco.Set<RegistroDeAuditoria>().Where(r => r.Acao == "recepcao.chegada").Select(r => r.Resumo).SingleAsync())
            .Should().Contain("endereço atualizado").And.Contain("convênio trocado").And.Contain("Pessoa com deficiência");

        var naFila = (await consultas.FilaAsync(Hoje)).Itens.Single();
        naFila.Prioridade.Should().Be(NivelDePrioridade.Legal);
        naFila.MotivosDaPrioridade.Should().Equal("60+", "Lactante", "Pessoa com deficiência");

        // Na próxima vez, a condição permanente (deficiência) já vem marcada; a passageira (lactante), não.
        var proxima = (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje.AddDays(1), new TimeOnly(9, 0), TipoDeAgendamento.Retorno, null))).Valor!.AgendamentoId;
        (await consultas.PrepararChegadaAsync(proxima))!.Prioridade.Should().Be(CondicaoDePrioridade.PessoaComDeficiencia);

        // Saída depois de atendido; a declaração usa a saída e fica registrada na ficha.
        (await a.Servico<IServicoDaFila>().RegistrarSaidaAsync(hoje)).Mensagem.Should().StartWith("A saída se registra depois de marcar atendido");
        (await atendimento.MarcarAtendidoAsync(hoje)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaFila>().RegistrarSaidaAsync(hoje)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaFila>().RegistrarSaidaAsync(hoje)).Sucesso.Should().BeFalse("saída registrada não se registra de novo");
        (await atendimento.EmitirDeclaracaoAsync(hoje)).Sucesso.Should().BeTrue();
        var ficha = (await a.Servico<IServicoDePacientes>().ObterAsync(c.Paciente))!;
        ficha.Declaracoes.Should().ContainSingle().Which.EmitidaPor.Should().Be("Joana Recepção");
    }

    [FatoComBanco]
    public async Task Chegada_sem_horario_so_para_quem_atende_por_ordem_de_chegada_e_nao_ocupa_a_grade()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var fila = a.Servico<IServicoDaFila>();
        var pre = await a.Servico<IServicoDePacientes>().PreCadastrarAsync(new DadosDoPreCadastro("Gustavo Exemplo Teles", new DateOnly(1986, 1, 15), "(11) 95555-0001"));
        pre.Sucesso.Should().BeTrue(pre.Mensagem);
        (await a.Servico<IServicoDePacientes>().PreCadastrarAsync(new DadosDoPreCadastro("Sem Nascimento Exemplo", null, "(11) 95555-0002"))).Campo.Should().Be("dataDeNascimento");
        (await a.Servico<IServicoDePacientes>().BuscarAsync("gustavo exemplo")).Single().FichaIncompleta.Should().BeTrue("pré-cadastro é ficha incompleta");
        // O CPF é opcional no balcão; dado, é conferido como no cadastro completo (formato e repetido).
        (await a.Servico<IServicoDePacientes>().PreCadastrarAsync(new DadosDoPreCadastro("Cpf Errado Exemplo", new DateOnly(1990, 5, 5), "(11) 95555-0003", Cpf: "123"))).Campo.Should().Be("cpf");
        (await a.Servico<IServicoDePacientes>().PreCadastrarAsync(new DadosDoPreCadastro("Com Cpf Exemplo", new DateOnly(1990, 5, 5), "(11) 95555-0004", Cpf: RecepcaoNoBancoTests.Cpf("731482650"))))
            .Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDePacientes>().PreCadastrarAsync(new DadosDoPreCadastro("Outro Com O Mesmo Cpf", new DateOnly(1991, 6, 6), "(11) 95555-0005", Cpf: RecepcaoNoBancoTests.Cpf("731482650"))))
            .Campo.Should().Be("cpf", "o mesmo CPF não vira dois pacientes");

        var pedido = new DadosDaChegadaSemHorario(pre.Valor, c.Profissional, TipoDeAgendamento.Consulta, null, CondicaoDePrioridade.Gestante);
        var recusa = await fila.ChegadaSemHorarioAsync(pedido);
        (recusa.Sucesso, recusa.Campo).Should().Be((false, "profissional"));
        recusa.Mensagem.Should().Contain("encaixe o paciente na agenda");

        (await fila.DefinirAtendimentoAsync(c.Profissional, true, c.Sala)).Sucesso.Should().BeTrue();
        var chegou = await fila.ChegadaSemHorarioAsync(pedido);
        chegou.Sucesso.Should().BeTrue(chegou.Mensagem);
        (await fila.ChegadaSemHorarioAsync(pedido)).Mensagem.Should().Contain("já está na fila de hoje");

        var item = (await a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje)).Itens.Single();
        (item.SemHorario, item.Situacao, item.Inicio, item.Prioridade).Should().Be((true, SituacaoDoAgendamento.Chegou, new TimeOnly(10, 0), NivelDePrioridade.Legal));
        (await a.Servico<IConsultasDaRecepcao>().HorariosLivresAsync(c.Profissional, Hoje)).Should().Contain(new TimeOnly(10, 0), "quem chegou sem horário não ocupa a grade");

        (await a.Servico<IServicoDePacientes>().AlterarAsync(pre.Valor, Ficha("Gustavo Exemplo Teles", new DateOnly(1986, 1, 15)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDePacientes>().BuscarAsync("gustavo exemplo")).Single().FichaIncompleta.Should().BeFalse("completar a ficha encerra o pré-cadastro");
    }

    [FatoComBanco]
    public async Task Ficha_traz_o_historico_com_faltas_e_quem_cancelou_contatos_e_a_autorizacao_so_com_senha_ou_sem()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var agenda = a.Servico<IServicoDaAgenda>();
        var pacientes = a.Servico<IServicoDePacientes>();
        var cancelado = (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje.AddDays(1), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        (await agenda.CancelarAsync(cancelado, "A paciente pediu")).Sucesso.Should().BeTrue();
        var falta = (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(14, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        a.Relogio.Hoje = Hoje.AddDays(1);
        (await a.Servico<IServicoDoAtendimento>().RegistrarFaltaAsync(falta)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = Hoje;

        (await pacientes.RegistrarContatoAsync(c.Paciente, MeioDeContato.Telefone, "")).Campo.Should().Be("resumo");
        (await pacientes.RegistrarContatoAsync(c.Paciente, MeioDeContato.WhatsApp, "Confirmou o horário de amanhã")).Sucesso.Should().BeTrue();

        a.Usuario.EntrarComoGestor();
        var guia = await a.Servico<IServicoDeGuias>().CriarAsync(new DadosDaGuia(TipoDeGuia.Consulta, c.Convenio, c.Paciente, "Helena Exemplo Prado", "BETA-9", null, Hoje,
            new ProfissionalDaGuia("Dra. Exemplo Fila", "CRM", "765432", "SP", "225125"), "SENHA-77", Hoje.AddDays(10), [(Consulta, null, 1)], null, TipoDeConsulta.Primeira));
        guia.Sucesso.Should().BeTrue(guia.Mensagem);

        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var ficha = (await pacientes.ObterAsync(c.Paciente))!;
        (ficha.Faltas, ficha.Cancelamentos).Should().Be((1, 1));
        ficha.Agendamentos.Single(x => x.AgendamentoId == cancelado).Should().Match<AgendamentoNaFicha>(x => x.CanceladoPor == "Joana Recepção" && x.MotivoDoCancelamento == "A paciente pediu");
        ficha.Contatos.Should().ContainSingle().Which.Should().Match<ContatoNaFicha>(x => x.Meio == MeioDeContato.WhatsApp && x.Por == "Joana Recepção");
        var daRecepcao = ficha.Guias.Should().ContainSingle().Subject;
        (daRecepcao.ComSenha, daRecepcao.Numero, daRecepcao.Senha, daRecepcao.Situacao, ficha.VeDetalheDaGuia).Should().Be((true, null, null, null, false), "a recepção vê só com senha/sem senha");

        a.Usuario.Entrar("Diego Faturamento", [.. DaRecepcao, PermissoesDoFaturamento.Ver]);
        var doFaturamento = (await pacientes.ObterAsync(c.Paciente))!.Guias!.Single();
        (doFaturamento.Senha, doFaturamento.Numero is not null, doFaturamento.Situacao).Should().Be(("SENHA-77", true, "Rascunho"));
    }

    [FatoComBanco]
    public async Task Mescla_passa_agendamentos_carteirinhas_titulos_e_guias_para_o_que_fica_com_trilha_e_o_duplicado_fica_desativado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var pacientes = a.Servico<IServicoDePacientes>();
        var duplicado = (await pacientes.PreCadastrarAsync(new DadosDoPreCadastro("Helena E. Prado", new DateOnly(1950, 3, 14), "(11) 96666-0001"))).Valor;
        var agendado = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(duplicado, c.Profissional, Hoje.AddDays(1), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, c.Convenio))).Valor!.AgendamentoId;
        (await pacientes.IncluirCarteirinhaAsync(duplicado, c.Convenio, "BETA-555", new DateOnly(2027, 1, 1))).Sucesso.Should().BeTrue();
        (await pacientes.RegistrarContatoAsync(duplicado, MeioDeContato.Telefone, "Ligou para marcar")).Sucesso.Should().BeTrue();

        a.Usuario.EntrarComoGestor();
        var (titulo, _) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, duplicado, "Consulta particular", null, await a.CategoriaAsync("1.01"), Hoje,
            [new ParcelaInformada(250m, Hoje.AddDays(30))]));
        var guia = (await a.Servico<IServicoDeGuias>().CriarAsync(new DadosDaGuia(TipoDeGuia.Consulta, c.Convenio, duplicado, "Helena E. Prado", "BETA-555", null, Hoje,
            new ProfissionalDaGuia("Dra. Exemplo Fila", "CRM", "765432", "SP", "225125"), null, null, [(Consulta, null, 1)], null, TipoDeConsulta.Primeira))).Valor;

        var mescla = a.Servico<IServicoDeMescla>();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        (await mescla.MesclarAsync(c.Paciente, duplicado, "duplicado")).Sucesso.Should().BeFalse("a recepção de partida não mescla: permissão própria");

        a.Usuario.Entrar("Marta Gerente", [.. DaRecepcao, PermissoesDaRecepcao.MesclarPacientes]);
        var previsao = (await mescla.PreverAsync(c.Paciente, duplicado)).Valor!;
        (previsao.Agendamentos, previsao.Carteirinhas, previsao.Titulos, previsao.Guias, previsao.Contatos, previsao.Impedimento).Should().Be((1, 1, 1, 1, 1, null));
        (await mescla.MesclarAsync(c.Paciente, duplicado, "")).Campo.Should().Be("motivo");
        var r = await mescla.MesclarAsync(c.Paciente, duplicado, "Cadastrada duas vezes no balcão");
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var banco = a.Banco();
        (await banco.Set<Agendamento>().SingleAsync(x => x.Id == agendado)).PacienteId.Should().Be(c.Paciente);
        (await banco.Set<CarteirinhaDoPaciente>().SingleAsync(x => x.Numero == "BETA-555")).PacienteId.Should().Be(c.Paciente);
        (await banco.Set<Titulo>().SingleAsync(x => x.Id == titulo)).ContraparteId.Should().Be(c.Paciente);
        var guiaMovida = await banco.Set<Guia>().SingleAsync(x => x.Id == guia);
        (guiaMovida.PacienteId, guiaMovida.PacienteNome).Should().Be((c.Paciente, "Helena E. Prado"), "o nome que foi na guia não muda");
        (await banco.Set<ContatoComPaciente>().CountAsync(x => x.PacienteId == c.Paciente)).Should().Be(1);
        var sai = await banco.Set<Contraparte>().SingleAsync(x => x.Id == duplicado);
        sai.Ativa.Should().BeFalse("o duplicado fica desativado, não apagado");
        (await banco.Set<Paciente>().SingleAsync(x => x.Id == duplicado)).MescladoNoId.Should().Be(c.Paciente);
        (await banco.Set<RegistroDeAuditoria>().Where(x => x.Acao == "paciente.mesclado").Select(x => x.Resumo).SingleAsync())
            .Should().Contain("1 agendamentos").And.Contain("1 títulos").And.Contain("1 guias");
        (await pacientes.BuscarAsync("helena e. prado")).Should().BeEmpty("o cadastro mesclado sai da busca");
        var ficha = (await pacientes.ObterAsync(c.Paciente))!;
        ficha.Mesclados.Should().ContainSingle().Which.Por.Should().Be("Marta Gerente");
        ficha.Agendamentos.Should().ContainSingle(x => x.AgendamentoId == agendado);

        (await mescla.MesclarAsync(c.Paciente, duplicado, "de novo")).Mensagem.Should().Contain("já foi mesclado");
        var outraPessoa = (await pacientes.CadastrarAsync(Ficha("Outra Exemplo Prado", new DateOnly(1950, 3, 14), RecepcaoNoBancoTests.Cpf("318237465")))).Valor;
        (await mescla.PreverAsync(c.Paciente, outraPessoa)).Valor!.Impedimento.Should().Contain("CPFs diferentes");
    }
}
