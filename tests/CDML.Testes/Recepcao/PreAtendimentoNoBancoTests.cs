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
/// O pré-atendimento sobre o motor e um PostgreSQL de verdade (dados fictícios): a central de confirmação (tentativas, confirmar,
/// desmarcar com a vaga que volta, a ordem e o progresso), a autorização prévia (a regra do cadastro do convênio, o pedido, a
/// resposta e a senha que chega na guia no mesmo salvamento do atendido) e a ligação recebida. Hoje é quinta, 12/11/2026, 10h.
/// </summary>
public class PreAtendimentoNoBancoTests
{
    private const string Ultrassom = "40901122";
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Amanha = new(2026, 11, 13);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.AutorizacaoPrevia, PermissoesDaRecepcao.RegistrarLigacao,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Convenio, Guid Profissional, Guid Paciente, Guid Outro);

    private static DadosDoPaciente Paciente(string nome, string telefone) =>
        new(nome, null, new DateOnly(1980, 3, 14), null, SexoDoPaciente.NaoInformado, telefone, null, null, null, false, false, false, null, null, null, null, null, null, false);

    /// <summary>Um convênio que pede autorização só no ultrassom; um profissional com grade das 8h às 12h; dois pacientes.</summary>
    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var contraparte = await a.ContraparteAsync("Convênio Beta Exemplo", TipoDeContraparte.Convenio);
        var convenio = await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "123457", await a.CategoriaAsync("1.03"),
            ExigeAutorizacao: ExigenciaDeAutorizacao.SoNosProcedimentos, ProcedimentosQueExigemAutorizacao: [Ultrassom]));
        convenio.Sucesso.Should().BeTrue(convenio.Mensagem);
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio.Valor, Ultrassom, "Ultrassom de abdome", 120m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        var prof = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dr. Exemplo Imagem", "CRM", "654322", "SP", "225320", "Ultrassonografia"));
        prof.Sucesso.Should().BeTrue(prof.Mensagem);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(12, 0))).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof.Valor, 20, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var pacientes = a.Servico<IServicoDePacientes>();
        var p1 = await pacientes.CadastrarAsync(Paciente("Paciente Exemplo Telefone", "(11) 90000-0201"));
        var p2 = await pacientes.CadastrarAsync(Paciente("Paciente Exemplo Retorno", "(11) 90000-0202"));
        p1.Sucesso.Should().BeTrue(p1.Mensagem);
        p2.Sucesso.Should().BeTrue(p2.Mensagem);
        return new Cenario(a, convenio.Valor, prof.Valor, p1.Valor, p2.Valor);
    }

    private static async Task<Guid> MarcarAsync(Cenario c, Guid paciente, DateOnly dia, int hora, int minuto = 0, Guid? convenio = null, string? codigo = null)
    {
        var r = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, c.Profissional, dia, new TimeOnly(hora, minuto),
            codigo is null ? TipoDeAgendamento.Consulta : TipoDeAgendamento.Exame, convenio, CodigoDoProcedimento: codigo));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    [FatoComBanco]
    public async Task Central_de_confirmacao_registra_cada_tentativa_confirma_e_desmarca_com_a_vaga_e_a_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var cedo = await MarcarAsync(c, c.Paciente, Amanha, 8);
        var tarde = await MarcarAsync(c, c.Outro, Amanha, 11);
        var consultas = a.Servico<IConsultasDoPreAtendimento>();
        var servico = a.Servico<IServicoDoPreAtendimento>();

        var fila = await consultas.FilaDeConfirmacaoAsync(Amanha);
        (fila.Confirmados, fila.Total).Should().Be((0, 2));
        fila.Itens.Select(i => i.Agendamento.AgendamentoId).Should().Equal(cedo, tarde);
        fila.Itens.Should().OnlyContain(i => i.Estado == EstadoDaConfirmacao.ALigar && i.PrimeiraVez && i.Roteiro.Count >= 2);
        fila.Itens[0].ACompletar.Should().Contain("CPF").And.Contain("se aceita receber a confirmação pelo WhatsApp");

        (await servico.RegistrarTentativaAsync(cedo, ResultadoDaConfirmacao.NaoAtendeu, null)).Sucesso.Should().BeTrue();
        var depois = await consultas.FilaDeConfirmacaoAsync(Amanha);
        depois.Itens.Select(i => (i.Agendamento.AgendamentoId, i.Estado)).Should()
            .Equal((tarde, EstadoDaConfirmacao.ALigar), (cedo, EstadoDaConfirmacao.Aguardando));
        depois.Itens[1].ProximaTentativa.Should().Be(a.Relogio.Agora + RegrasDaConfirmacao.IntervaloEntreTentativas);

        var confirmou = await servico.RegistrarTentativaAsync(tarde, ResultadoDaConfirmacao.Confirmou, "Falou com a filha");
        confirmou.Sucesso.Should().BeTrue(confirmou.Mensagem);
        confirmou.Valor!.VagaAberta.Should().BeNull();
        var desmarcou = await servico.RegistrarTentativaAsync(cedo, ResultadoDaConfirmacao.Desmarcou, null);
        desmarcou.Sucesso.Should().BeTrue(desmarcou.Mensagem);
        desmarcou.Valor!.VagaAberta.Should().Be(new VagaPedida(c.Profissional, Amanha, new TimeOnly(8, 0)));

        var banco = a.Banco();
        var ags = await banco.Set<Agendamento>().ToDictionaryAsync(x => x.Id);
        (ags[tarde].Situacao, ags[tarde].ConfirmadoPorNome).Should().Be((SituacaoDoAgendamento.Confirmado, "Joana Recepção"));
        (ags[cedo].Situacao, ags[cedo].MotivoDoCancelamento).Should().Be((SituacaoDoAgendamento.Cancelado, "O paciente desmarcou na ligação de confirmação."));
        (await banco.Set<ContatoDoAgendamento>().CountAsync()).Should().Be(3, "cada tentativa é um contato do horário, o mesmo que a agenda mostra");
        (await banco.Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "confirmacao.tentativa")).Should().Be(3);
        (await banco.Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "agenda.cancelado")).Should().Be(1);

        var fim = await consultas.FilaDeConfirmacaoAsync(Amanha);
        (fim.Confirmados, fim.Total).Should().Be((1, 1), "o desmarcado sai da conta");
        (await servico.RegistrarTentativaAsync(cedo, ResultadoDaConfirmacao.Confirmou, null)).Campo.Should().Be("situacao", "horário desmarcado não recebe outra tentativa");
    }

    [FatoComBanco]
    public async Task Autorizacao_nasce_da_regra_do_convenio_a_recepcao_registra_e_a_senha_chega_na_guia()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await a.Servico<IServicoDePacientes>().IncluirCarteirinhaAsync(c.Paciente, c.Convenio, "BETA-001", new DateOnly(2027, 6, 30))).Sucesso.Should().BeTrue();
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(11, 0), TipoDeAgendamento.Exame, c.Convenio,
            CodigoDoProcedimento: Ultrassom));
        marcado.Valor!.Avisos.Should().ContainSingle(x => x.Contains("Pré-atendimento › Autorizações", StringComparison.Ordinal), "a pendência nasce ao marcar");
        var exame = marcado.Valor.AgendamentoId;
        var consulta = await MarcarAsync(c, c.Paciente, Amanha, 9, convenio: c.Convenio);

        var consultas = a.Servico<IConsultasDoPreAtendimento>();
        var fila = await consultas.AutorizacoesAsync();
        fila.Itens.Should().ContainSingle("a consulta (código da agenda) não está na lista do convênio").Which.Should()
            .Match<LinhaDeAutorizacaoPrevia>(l => l.Agendamento.AgendamentoId == exame && l.Estado == EstadoDaAutorizacaoPrevia.APedir && l.Urgente && l.Codigo == Ultrassom);
        (await consultas.AvisosAsync()).Should().Be(new AvisosDoPreAtendimento(1, Hoje));

        var servico = a.Servico<IServicoDoPreAtendimento>();
        (await servico.PedirAutorizacaoAsync(consulta, null)).Campo.Should().Be("convenio", "pelo cadastro, a consulta não precisa");
        (await servico.PedirAutorizacaoAsync(exame, "PR-77")).Sucesso.Should().BeTrue();
        (await servico.RegistrarAutorizadaAsync(exame, new DadosDaAutorizacaoPrevia("S-123", Hoje, Hoje.AddDays(-1)))).Campo.Should().Be("validade");
        (await servico.RegistrarAutorizadaAsync(exame, new DadosDaAutorizacaoPrevia("S-123", Hoje, Hoje.AddDays(30)))).Sucesso.Should().BeTrue();

        var linha = (await consultas.AutorizacoesAsync()).Itens.Single();
        (linha.Estado, linha.TemSenha, linha.Senha, linha.Protocolo).Should().Be((EstadoDaAutorizacaoPrevia.Autorizada, true, (string?)null, "PR-77"),
            "a recepção vê que há senha; a senha em si só quem tem Faturamento.Ver");
        (await consultas.AvisosAsync()).AutorizacoesUrgentes.Should().Be(0);

        var atendimento = a.Servico<IServicoDoAtendimento>();
        (await atendimento.RegistrarChegadaAsync(exame, new ConferenciaDaChegada("(11) 90000-0201", "BETA-001", new DateOnly(2027, 6, 30)))).Sucesso.Should().BeTrue();
        var concluido = await atendimento.MarcarAtendidoAsync(exame);
        concluido.Valor.Should().Be(new AtendimentoConcluido(GuiaDoAtendimento.Enviada, null), concluido.Mensagem);

        var banco = a.Banco();
        var guia = await banco.Set<Guia>().SingleAsync();
        (guia.SenhaDaAutorizacao, guia.DataDaAutorizacao, guia.ValidadeDaSenha).Should().Be(("S-123", Hoje, Hoje.AddDays(30)), "a senha da recepção vai na guia: um dado, um lugar");
        (await banco.Set<AutorizacaoDoAgendamento>().SingleAsync()).Pedidos.Should().Be(1);
        (await banco.Set<RegistroDeAuditoria>().Where(r => r.Acao.StartsWith("autorizacao.")).Select(r => r.Acao).ToListAsync()).Should()
            .BeEquivalentTo(["autorizacao.pedida", "autorizacao.autorizada"]);
        (await banco.Set<RegistroDeAuditoria>().Where(r => r.Acao == "autorizacao.autorizada").Select(r => r.Resumo).SingleAsync()).Should().NotContain("S-123", "a trilha não espalha a senha");
    }

    [FatoComBanco]
    public async Task Negada_volta_a_fila_e_pode_ser_pedida_de_novo_e_o_financeiro_trabalha_so_as_autorizacoes()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var exame = await MarcarAsync(c, c.Outro, Amanha, 10, convenio: c.Convenio, codigo: Ultrassom);
        var servico = a.Servico<IServicoDoPreAtendimento>();
        (await servico.RegistrarNegadaAsync(exame, " ")).Campo.Should().Be("motivo");
        (await servico.RegistrarNegadaAsync(exame, "Falta o pedido médico")).Sucesso.Should().BeTrue();
        var consultas = a.Servico<IConsultasDoPreAtendimento>();
        (await consultas.AutorizacoesAsync()).Itens.Single().Should().Match<LinhaDeAutorizacaoPrevia>(l => l.Estado == EstadoDaAutorizacaoPrevia.Negada && l.MotivoDaNegativa == "Falta o pedido médico");

        a.Usuario.Entrar("Fábio Financeiro", [PermissoesDaRecepcao.AutorizacaoPrevia, PermissoesDoFaturamento.Ver]);
        (await servico.PedirAutorizacaoAsync(exame, "PR-90")).Sucesso.Should().BeTrue();
        (await servico.RegistrarAutorizadaAsync(exame, new DadosDaAutorizacaoPrevia("S-900", Hoje, null))).Sucesso.Should().BeTrue();
        (await consultas.AutorizacoesAsync()).Itens.Single().Senha.Should().Be("S-900", "quem fatura vê a senha");
        (await a.Banco().Set<AutorizacaoDoAgendamento>().SingleAsync()).Pedidos.Should().Be(2);
        var semVer = () => consultas.FilaDeConfirmacaoAsync(Amanha);
        await semVer.Should().ThrowAsync<UnauthorizedAccessException>("o financeiro não vê a central de confirmação");
        (await servico.RegistrarLigacaoAsync(new DadosDaLigacao(null, MotivoDaLigacao.Informacao, null, null))).Sucesso.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Ligacao_recebida_mostra_o_paciente_ao_telefone_e_entra_no_indicador_do_dia()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var exame = await MarcarAsync(c, c.Paciente, Amanha, 10, convenio: c.Convenio, codigo: Ultrassom);
        var doOutro = await MarcarAsync(c, c.Outro, Amanha, 11);
        var consultas = a.Servico<IConsultasDoPreAtendimento>();

        var aoTelefone = await consultas.PacienteAoTelefoneAsync(c.Paciente);
        aoTelefone!.Proximos.Select(p => p.AgendamentoId).Should().Equal(exame);
        aoTelefone.Pendencias.Should().Contain(p => p.StartsWith("Carteirinha", StringComparison.OrdinalIgnoreCase) || p.Contains("carteirinha", StringComparison.Ordinal));
        aoTelefone.Pendencias.Should().Contain(p => p.Contains("Autorização do convênio", StringComparison.Ordinal));
        (await consultas.PacienteAoTelefoneAsync(Guid.NewGuid())).Should().BeNull();

        var servico = a.Servico<IServicoDoPreAtendimento>();
        (await servico.RegistrarLigacaoAsync(new DadosDaLigacao(c.Paciente, MotivoDaLigacao.Remarcar, doOutro, null))).Campo.Should().Be("agendamento", "o horário tem de ser do paciente");
        (await servico.RegistrarLigacaoAsync(new DadosDaLigacao(c.Paciente, MotivoDaLigacao.Remarcar, exame, null))).Sucesso.Should().BeTrue();
        (await servico.RegistrarLigacaoAsync(new DadosDaLigacao(null, MotivoDaLigacao.Informacao, null, "Endereço"))).Sucesso.Should().BeTrue();
        (await servico.RegistrarLigacaoAsync(new DadosDaLigacao(c.Outro, MotivoDaLigacao.Remarcar, null, null))).Sucesso.Should().BeTrue();

        var dia = await consultas.LigacoesDoDiaAsync(Hoje);
        dia.Itens.Should().HaveCount(3);
        dia.PorMotivo.Should().Equal(new ContagemPorMotivo(MotivoDaLigacao.Remarcar, 2), new ContagemPorMotivo(MotivoDaLigacao.Informacao, 1));
        dia.PorHora.Should().Equal(new ContagemPorHora(10, 3));
        dia.Itens.Should().Contain(l => l.Paciente == null && l.Observacao == "Endereço");
        (await consultas.LigacoesDoDiaAsync(Amanha)).Itens.Should().BeEmpty();
        (await consultas.PacienteAoTelefoneAsync(c.Paciente))!.UltimaLigacao!.Motivo.Should().Be(MotivoDaLigacao.Remarcar);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "ligacao.recebida")).Should().Be(3);
    }
}
