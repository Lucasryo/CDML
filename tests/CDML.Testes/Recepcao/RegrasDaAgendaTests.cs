using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>As regras da agenda e da ficha, sem banco: uma regra, um lugar, um teste (dados fictícios).</summary>
public class RegrasDaAgendaTests
{
    private static readonly Autor Recepcionista = new(Guid.NewGuid(), "Joana Recepção");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateTime AgoraNaClinica = Agora.DateTime;
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly Guid Profissional = Guid.NewGuid();

    /// <summary>Segunda a sexta, 08:00–12:00 com pausa 10:00–10:30, consultas de 30 minutos.</summary>
    private static AgendaDoProfissional Grade() => AgendaDoProfissional.Criar(Profissional, 30,
        Enumerable.Range(1, 5).Select(d => new TurnoDaAgenda((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(12, 0), new TimeOnly(10, 0), new TimeOnly(10, 30))),
        "10101012", null, Recepcionista, Agora);

    private static Agendamento Marcado(DateOnly data, int hora, int minuto = 0) =>
        Agendamento.Marcar(Guid.NewGuid(), Profissional, data, new TimeOnly(hora, minuto), 30, TipoDeAgendamento.Consulta, null, false, null, null, Recepcionista, Agora);

    private static Action Conferir(DateOnly data, int hora, int minuto = 0, bool encaixe = false, IEnumerable<Agendamento>? outros = null,
        IEnumerable<BloqueioDaAgenda>? bloqueios = null, string? feriado = null, AgendaDoProfissional? agenda = null, Guid? ignorar = null) =>
        () => RegrasDaAgenda.Conferir(new HorarioPedido(Profissional, data, new TimeOnly(hora, minuto), 30, encaixe, ignorar), agenda ?? Grade(), outros ?? [], bloqueios ?? [], feriado, AgoraNaClinica);

    [Fact]
    public void Grade_gera_os_horarios_pulando_a_pausa()
    {
        var horarios = Grade().Horarios(Hoje).Select(h => h.Inicio.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        horarios.Should().Equal("08:00", "08:30", "09:00", "09:30", "10:30", "11:00", "11:30");
        Grade().Horarios(new DateOnly(2026, 11, 14)).Should().BeEmpty("sábado não está na grade");
    }

    [Fact]
    public void Grade_recusa_duracao_fora_da_escala_dia_repetido_e_pausa_fora_do_turno()
    {
        var turno = new TurnoDaAgenda(DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(12, 0), null, null);
        var duracao = () => AgendaDoProfissional.Criar(Profissional, 7, [turno], null, null, Recepcionista, Agora);
        duracao.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("duracao");
        var repetido = () => AgendaDoProfissional.Criar(Profissional, 30, [turno, turno], null, null, Recepcionista, Agora);
        repetido.Should().Throw<RegraVioladaException>().WithMessage("Segunda aparece duas vezes*");
        var pausa = () => new TurnoDaAgenda(DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(12, 0), new TimeOnly(12, 0), new TimeOnly(13, 0));
        pausa.Should().Throw<RegraVioladaException>().WithMessage("Segunda: a pausa fica dentro do horário*");
        var codigo = () => AgendaDoProfissional.Criar(Profissional, 30, [turno], "123", null, Recepcionista, Agora);
        codigo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("procedimento");
    }

    [Fact]
    public void Nao_marca_no_passado_nem_em_feriado_nem_em_bloqueio_mesmo_como_encaixe()
    {
        Conferir(Hoje, 9, 30).Should().Throw<RegraVioladaException>().WithMessage("Este horário já passou*");
        Conferir(Hoje, 9, 30, encaixe: true).Should().Throw<RegraVioladaException>("encaixe também não volta no tempo");
        Conferir(Hoje, 10, 30).Should().NotThrow();

        var feriado = new DateOnly(2026, 11, 20);
        Conferir(feriado, 9, feriado: "Consciência Negra").Should().Throw<RegraVioladaException>().WithMessage("20/11 é feriado (Consciência Negra)*");

        var ferias = BloqueioDaAgenda.Criar(Profissional, new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 18), null, null, "Férias", Recepcionista, Agora);
        Conferir(new DateOnly(2026, 11, 17), 9, bloqueios: [ferias]).Should().Throw<RegraVioladaException>().WithMessage("Agenda bloqueada neste horário (Férias)*");
        Conferir(new DateOnly(2026, 11, 17), 9, encaixe: true, bloqueios: [ferias]).Should().Throw<RegraVioladaException>("bloqueio vale também para o encaixe");
        Conferir(new DateOnly(2026, 11, 19), 9, bloqueios: [ferias]).Should().NotThrow();

        var manutencao = BloqueioDaAgenda.Criar(null, Hoje.AddDays(1), Hoje.AddDays(1), new TimeOnly(11, 0), new TimeOnly(12, 0), "Manutenção do aparelho", Recepcionista, Agora);
        Conferir(Hoje.AddDays(1), 11, 30, bloqueios: [manutencao]).Should().Throw<RegraVioladaException>("bloqueio da clínica toda, só no horário");
        Conferir(Hoje.AddDays(1), 9, bloqueios: [manutencao]).Should().NotThrow();
        manutencao.Remover(Recepcionista, Agora);
        Conferir(Hoje.AddDays(1), 11, 30, bloqueios: [manutencao]).Should().NotThrow("bloqueio removido não vale mais (e fica guardado)");
        manutencao.RemovidoPorNome.Should().Be("Joana Recepção");
    }

    [Fact]
    public void Fora_da_grade_e_por_cima_de_outro_paciente_so_como_encaixe()
    {
        var amanha = Hoje.AddDays(1);
        Conferir(amanha, 7).Should().Throw<RegraVioladaException>().WithMessage("Fora do horário da clínica*");
        Conferir(amanha, 10, 0).Should().Throw<RegraVioladaException>("10:00 é a pausa").WithMessage("Fora do horário da clínica*");
        Conferir(amanha, 7, encaixe: true).Should().NotThrow();

        var ocupado = Marcado(amanha, 9);
        Conferir(amanha, 9, outros: [ocupado]).Should().Throw<RegraVioladaException>().WithMessage("Já há um paciente às 09:00*");
        Conferir(amanha, 8, 45, encaixe: true, outros: [ocupado]).Should().NotThrow("encaixe é marcado por cima de propósito");
        Conferir(amanha, 9, outros: [ocupado], ignorar: ocupado.Id).Should().NotThrow("remarcar não conflita com ele mesmo");

        ocupado.Cancelar("O paciente pediu", Recepcionista, Agora);
        Conferir(amanha, 9, outros: [ocupado]).Should().NotThrow("cancelado libera o horário");

        var semGrade = () => RegrasDaAgenda.Conferir(new HorarioPedido(Profissional, amanha, new TimeOnly(9, 0), 30, false), null, [], [], null, AgoraNaClinica);
        semGrade.Should().Throw<RegraVioladaException>().WithMessage("A clínica ainda não tem horário de funcionamento*");
    }

    [Fact]
    public void Horarios_livres_tiram_o_ocupado_o_bloqueado_e_o_que_ja_passou()
    {
        var livres = RegrasDaAgenda.HorariosLivres(Grade(), Hoje, [Marcado(Hoje, 11)], [], null, AgoraNaClinica).Select(h => h.Inicio.Hour * 100 + h.Inicio.Minute);
        livres.Should().Equal(1030, 1130);
        RegrasDaAgenda.HorariosLivres(Grade(), Hoje.AddDays(1), [], [], "Feriado", AgoraNaClinica).Should().BeEmpty();
    }

    [Fact]
    public void Convenio_sem_carteirinha_valida_na_data_so_avisa()
    {
        var convenio = Guid.NewGuid();
        var data = new DateOnly(2026, 12, 10);
        RegrasDaAgenda.AvisoDeCarteirinha(null, [], data).Should().BeNull("particular não tem carteirinha");
        RegrasDaAgenda.AvisoDeCarteirinha(convenio, [], data).Should().StartWith("O paciente não tem carteirinha cadastrada");
        RegrasDaAgenda.AvisoDeCarteirinha(convenio, [new(convenio, "A-1", new DateOnly(2026, 11, 30), true)], data)
            .Should().Be("A carteirinha venceu em 30/11/2026, antes do atendimento: peça a carteirinha nova na chegada.");
        RegrasDaAgenda.AvisoDeCarteirinha(convenio, [new(convenio, "A-1", new DateOnly(2026, 11, 30), true), new(convenio, "A-2", new DateOnly(2027, 6, 30), true)], data).Should().BeNull();
        RegrasDaAgenda.AvisoDeCarteirinha(convenio, [new(convenio, "A-2", new DateOnly(2027, 6, 30), false)], data).Should().StartWith("O paciente não tem carteirinha", "desativada não conta");
        RegrasDaAgenda.CarteirinhaDoDia(convenio, [new(convenio, "A-1", new DateOnly(2026, 11, 30), true), new(convenio, "A-2", null, true)], data)!.Numero.Should().Be("A-2");
    }

    [Fact]
    public void O_caminho_do_paciente_no_dia()
    {
        var a = Marcado(Hoje, 11);
        a.Confirmar(Recepcionista, Agora);
        a.Situacao.Should().Be(SituacaoDoAgendamento.Confirmado);
        a.Invoking(x => x.Confirmar(Recepcionista, Agora)).Should().Throw<RegraVioladaException>().WithMessage("Este horário já está confirmado.");
        a.Invoking(x => x.RegistrarFalta(Recepcionista, Agora, AgoraNaClinica)).Should().Throw<RegraVioladaException>().WithMessage("A falta só se registra depois do horário*");
        a.Invoking(x => x.MarcarAtendido(Recepcionista, Agora)).Should().Throw<RegraVioladaException>().WithMessage("Só se marca atendido quem chegou*");
        a.RegistrarChegada(Hoje, Recepcionista, Agora);
        a.IniciarAtendimento(Agora.AddMinutes(10));
        a.MarcarAtendido(Recepcionista, Agora.AddMinutes(40));
        (a.Situacao, a.Guia, a.ChegouEm, a.AtendidoEm).Should().Be((SituacaoDoAgendamento.Atendido, GuiaDoAtendimento.NaoSeAplica, Agora, Agora.AddMinutes(40)));
        a.Invoking(x => x.Cancelar("x", Recepcionista, Agora)).Should().Throw<RegraVioladaException>("atendido não se cancela");

        var amanha = Marcado(Hoje.AddDays(1), 9);
        amanha.Invoking(x => x.RegistrarChegada(Hoje, Recepcionista, Agora)).Should().Throw<RegraVioladaException>().WithMessage("Este agendamento é de 13/11/2026*");
        amanha.Invoking(x => x.Cancelar(" ", Recepcionista, Agora)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
        amanha.Confirmar(Recepcionista, Agora);
        amanha.Remarcar(Hoje.AddDays(2), new TimeOnly(8, 30), 30, false);
        (amanha.Situacao, amanha.ConfirmadoEm, amanha.Remarcacoes).Should().Be((SituacaoDoAgendamento.Agendado, null, 1), "a confirmação era do horário antigo");
        amanha.Cancelar("Profissional em congresso", Recepcionista, Agora);
        (amanha.Situacao, amanha.CanceladoPorNome, amanha.MotivoDoCancelamento, amanha.Ocupa).Should().Be((SituacaoDoAgendamento.Cancelado, "Joana Recepção", "Profissional em congresso", false));

        var antes = Marcado(Hoje, 8);
        antes.RegistrarFalta(Recepcionista, Agora, AgoraNaClinica);
        antes.Situacao.Should().Be(SituacaoDoAgendamento.Faltou);
    }

    [Fact]
    public void Atendido_de_convenio_comeca_com_a_guia_pendente_ate_o_rascunho_nascer()
    {
        var a = Agendamento.Marcar(Guid.NewGuid(), Profissional, Hoje, new TimeOnly(11, 0), 30, TipoDeAgendamento.Retorno, Guid.NewGuid(), false, null, null, Recepcionista, Agora);
        a.RegistrarChegada(Hoje, Recepcionista, Agora);
        a.MarcarAtendido(Recepcionista, Agora);
        a.Guia.Should().Be(GuiaDoAtendimento.Pendente);
        var guia = Guid.NewGuid();
        a.RegistrarGuia(guia);
        (a.Guia, a.GuiaId, a.MotivoDaGuiaPendente).Should().Be((GuiaDoAtendimento.Enviada, guia, null));
        a.Invoking(x => x.RegistrarGuia(Guid.NewGuid())).Should().Throw<RegraVioladaException>("uma guia por atendimento");
    }

    [Fact]
    public void Ficha_devolve_todos_os_erros_de_uma_vez_e_nascimento_no_futuro_nao_pede_responsavel()
    {
        // B8 da v13: antes, um erro por clique (4 cliques para ver tudo).
        var ficha = new FichaInformada(null, new DateOnly(2090, 1, 1), SexoDoPaciente.NaoInformado, "1", null, null, "2", "111.111.111-11", null);
        var erros = Paciente.ErrosDaFicha(ficha, Hoje);
        erros.Select(e => e.Campo).Should().BeEquivalentTo(["dataDeNascimento", "telefoneSecundario", "responsavelTelefone", "responsavelCpf"],
            "todos de uma vez; e 2090 é erro de ano, não 'menor de idade'");
        Paciente.MenorDeIdade(new DateOnly(2090, 1, 1), Hoje).Should().BeFalse();

        var contraparte = Contraparte.Criar(TipoDeContraparte.Paciente, "Pessoa Exemplo Erros", null, Agora);
        var criar = () => Paciente.Criar(contraparte, ficha, Hoje, Recepcionista, Agora);
        criar.Should().Throw<RegrasVioladasException>().Which.Erros.Should().HaveCount(4);
    }

    [Fact]
    public void Ficha_pede_responsavel_do_menor_e_confere_nascimento_e_cpf_do_responsavel()
    {
        var contraparte = Contraparte.Criar(TipoDeContraparte.Paciente, "Criança Exemplo Teste", null, Agora);
        FichaInformada Ficha(DateOnly? nascimento, string? responsavel = null, string? cpf = null) =>
            new(null, nascimento, SexoDoPaciente.NaoInformado, null, responsavel, null, null, cpf, null);

        var menor = () => Paciente.Criar(contraparte, Ficha(new DateOnly(2016, 5, 1)), Hoje, Recepcionista, Agora);
        menor.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("responsavelNome");
        var futuro = () => Paciente.Criar(contraparte, Ficha(Hoje.AddDays(1)), Hoje, Recepcionista, Agora);
        futuro.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("dataDeNascimento");
        var cpfRuim = () => Paciente.Criar(contraparte, Ficha(new DateOnly(2016, 5, 1), "Responsável Exemplo", "111.111.111-11"), Hoje, Recepcionista, Agora);
        cpfRuim.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("responsavelCpf");

        var ficha = Paciente.Criar(contraparte, Ficha(new DateOnly(2016, 5, 1), "Responsável Exemplo"), Hoje, Recepcionista, Agora);
        ficha.Id.Should().Be(contraparte.Id, "a ficha é da mesma pessoa da contraparte");
        Paciente.Idade(new DateOnly(2008, 11, 13), Hoje).Should().Be(17);
        Paciente.MenorDeIdade(new DateOnly(2008, 11, 12), Hoje).Should().BeFalse("faz 18 hoje");
        Paciente.NomeParaChamar("Nome Civil", "Nome Social").Should().Be("Nome Social");

        var fornecedor = Contraparte.Criar(TipoDeContraparte.Fornecedor, "Fornecedor Exemplo", null, Agora);
        var errado = () => Paciente.Criar(fornecedor, Ficha(null), Hoje, Recepcionista, Agora);
        errado.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("paciente");
    }
}
