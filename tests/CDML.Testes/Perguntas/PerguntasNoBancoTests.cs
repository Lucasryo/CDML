using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Perguntas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Perguntas;

/// <summary>
/// v111 "Pergunte ao CDML" sobre o motor e um PostgreSQL de verdade (dados fictícios; o cenário do balcão: quinta, 12/11/2026,
/// 10h). Os números da resposta são os mesmos das telas: o recebido bate com as Entradas e saídas, o que falta receber com Contas a
/// receber e os livres com o Agendar. Sem a permissão do dado, a resposta é nula.
/// </summary>
public class PerguntasNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly Guid JoanaId = Guid.NewGuid();

    private static readonly string[] DoGestor =
        [.. UsuarioFalso.TodasAsPermissoes, .. BalcaoNoBancoTests.DaRecepcao, PermissoesDoConsultorio.Atender, PermissoesDoAcesso.ConfigurarRecursos];

    private static void Joana(AmbienteComBanco a) => a.Usuario.Entrar("Joana Recepção", BalcaoNoBancoTests.DaRecepcao, JoanaId);

    private static Task<RespostaDaPergunta?> PerguntarAsync(AmbienteComBanco a, string frase, CorrecaoDaPergunta? correcao = null) =>
        a.Servico<IServicoDePerguntas>().ResponderAsync(frase, correcao);

    [FatoComBanco]
    public async Task O_recebido_bate_com_as_entradas_e_saidas_por_periodo_e_por_forma()
    {
        var c = await BalcaoNoBancoTests.CenarioAsync();
        await using var a = c.A;
        var pago = await a.Servico<IServicoDoBalcao>().ReceberAsync(BalcaoNoBancoTests.Pagamento(c.Agendamento,
            new ParteInformada(FormaNoBalcao.Pix, 150m), new ParteInformada(FormaNoBalcao.Dinheiro, 200m)));
        pago.Sucesso.Should().BeTrue(pago.Mensagem);

        var hoje = (await PerguntarAsync(a, "quanto recebi hoje"))!;
        (hoje.Intencao, hoje.Valor).Should().Be((IntencaoDaPergunta.QuantoRecebi, 350m));
        hoje.Valor.Should().Be((await a.Servico<IServicoDasEntradasESaidas>().DiaAsync(new FiltroDoDia(Hoje))).Entrou, "o mesmo número da tela Entradas e saídas");
        hoje.Entendido.Should().Equal("Recebido no balcão", "hoje, 12/11");
        hoje.Linhas!.Select(l => l.Texto).Should().Equal("PIX", "Dinheiro");
        hoje.Destino.Should().Be(new DestinoDaResposta(TelaDaResposta.EntradasESaidas, "Abrir Entradas e saídas de 12/11", Hoje));
        hoje.Periodos!.Single(p => p.Atual).Rotulo.Should().Be("Hoje");

        var pix = (await PerguntarAsync(a, "Quanto entrou em PIX essa semana?"))!;
        pix.Valor.Should().Be(150m);
        pix.Linhas.Should().BeNull("uma forma só: o número já diz tudo");
        pix.Entendido.Should().Equal("Recebido no balcão", "essa semana, 09/11 a 15/11", "PIX");
        pix.Destino!.Dia.Should().Be(Hoje, "a semana ainda não acabou: a tela abre no último dia que já passou");

        (await PerguntarAsync(a, "quanto recebi ontem"))!.Valor.Should().Be(0m, "ontem não entrou nada: zero é resposta, não silêncio");
        (await PerguntarAsync(a, "quanto recebi hoje", new CorrecaoDaPergunta("ontem")))!.Entendido.Should().Contain("ontem, 11/11", "o 'não era isso' troca o período");
        (await PerguntarAsync(a, "quanto recebi amanhã"))!.Valor.Should().Be(0m);

        // Quem só atende não vê o dinheiro; quem não tem nada não recebe pergunta pronta.
        a.Usuario.Entrar("Dra. Exemplo", [PermissoesDoConsultorio.Atender]);
        (await PerguntarAsync(a, "quanto recebi hoje")).Should().BeNull("sem a permissão do dado, não responde");
        (await PerguntarAsync(a, "quem faltou hoje")).Should().BeNull();
        (await a.Servico<IServicoDePerguntas>().SugestoesAsync()).Should().BeEmpty("nem sugere");
    }

    [FatoComBanco]
    public async Task Faltas_livres_pacientes_do_dia_e_proximo_horario_saem_da_agenda()
    {
        var c = await BalcaoNoBancoTests.CenarioAsync();
        await using var a = c.A;
        var agenda = a.Servico<IServicoDaAgenda>();
        var outra = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Bruna Paciente Fictícia", null, new DateOnly(1975, 6, 2),
            RecepcaoNoBancoTests.Cpf("302918475"), SexoDoPaciente.Feminino, "(11) 90000-0002", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        a.Relogio.Hoje = Hoje.AddDays(-1); // marcado na véspera para hoje às 9h; o relógio do teste marca 10h
        var deManha = await agenda.MarcarAsync(new DadosDoAgendamento(outra, c.Profissional, Hoje, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null));
        deManha.Sucesso.Should().BeTrue(deManha.Mensagem);
        a.Relogio.Hoje = Hoje;
        (await a.Servico<IServicoDoAtendimento>().RegistrarFaltaAsync(deManha.Valor!.AgendamentoId)).Sucesso.Should().BeTrue();
        (await agenda.MarcarAsync(new DadosDoAgendamento(outra, c.Profissional, Hoje.AddDays(1), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null))).Sucesso.Should().BeTrue();

        var faltas = (await PerguntarAsync(a, "quem faltou hoje"))!;
        (faltas.Numero, faltas.Destino!.Tela, faltas.Destino.Dia).Should().Be(("1 falta", TelaDaResposta.RecepcaoDoDia, Hoje));
        faltas.Linhas.Should().ContainSingle().Which.Should().Be(new LinhaDaResposta("Bruna Paciente Fictícia", "09:00 · Dra. Exemplo Balcão"));
        (await PerguntarAsync(a, "quem faltou ontem"))!.Numero.Should().Be("Ninguém faltou");

        var livres = (await PerguntarAsync(a, "horários livres da dra exemplo amanhã"))!;
        var doAgendar = (await a.Servico<IConsultasDaAgenda>().LivresDoDiaAsync(c.Profissional, Hoje.AddDays(1))).Horarios;
        doAgendar.Should().NotBeEmpty().And.NotContain(new TimeOnly(9, 0), "amanhã às 9h já está marcado");
        livres.Numero.Should().Be($"{doAgendar.Count} horários livres", "os mesmos livres do Agendar");
        livres.Entendido.Should().Equal("Horários livres", "amanhã, 13/11", "Dra. Exemplo Balcão");
        livres.Destino.Should().Be(new DestinoDaResposta(TelaDaResposta.Agendar, "Agendar com Dra. Exemplo Balcão", Hoje.AddDays(1), c.Profissional));

        var doDia = (await PerguntarAsync(a, "pacientes da dra exemplo balcao hoje"))!;
        doDia.Numero.Should().Be("2 pacientes", "quem faltou continua na lista do dia; o cancelado não");
        doDia.Linhas!.Select(l => l.Texto).Should().Equal("Bruna Paciente Fictícia", "Paciente Exemplo Balcão");

        var proximo = (await PerguntarAsync(a, "próximo horário de bruna paciente"))!;
        (proximo.Numero, proximo.Destino!.Dia).Should().Be(("Sexta-feira, 13/11 às 09:00", Hoje.AddDays(1)));
        (await PerguntarAsync(a, "próximo horário de paciente exemplo balcão"))!.Numero.Should().Be("Sem horário marcado", "quem já chegou hoje não tem horário à frente");

        var marcar = (await PerguntarAsync(a, "marcar bruna paciente com dra exemplo amanhã"))!;
        marcar.Destino.Should().Be(new DestinoDaResposta(TelaDaResposta.Agendar, "Agendar para Bruna Paciente Fictícia", Hoje.AddDays(1), c.Profissional, outra));
        marcar.Numero.Should().Be($"{doAgendar.Count} horários livres");
        (await PerguntarAsync(a, "abrir ficha de bruna paciente"))!.Destino.Should().Be(new DestinoDaResposta(TelaDaResposta.Ficha, "Abrir a ficha de Bruna Paciente Fictícia", PacienteId: outra));

        // Nome que não existe: sem resposta (a busca normal segue). Nome que casa com dois: o cartão pergunta qual.
        (await PerguntarAsync(a, "pacientes do dr inexistente hoje")).Should().BeNull();
        (await PerguntarAsync(a, "abrir ficha de fulano inexistente")).Should().BeNull();
        var qual = (await PerguntarAsync(a, "próximo horário de pac"))!;
        (qual.Pergunta, qual.Destino).Should().Be(("Qual paciente?", null));
        qual.Escolhas!.Select(e => e.Rotulo).Should().BeEquivalentTo("Paciente Exemplo Balcão", "Bruna Paciente Fictícia");
        (await PerguntarAsync(a, "próximo horário de pac", qual.Escolhas!.Single(e => e.Rotulo.StartsWith("Bruna", StringComparison.Ordinal)).Correcao))!
            .Numero.Should().Be("Sexta-feira, 13/11 às 09:00", "a escolha responde a mesma pergunta");

        // Dois profissionais com o mesmo nome: pergunta qual; a escolha vale como correção.
        a.Usuario.Entrar("Renata Gestora", UsuarioFalso.TodasAsPermissoes);
        var segundo = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dr. Exemplo Segundo", "CRM", "654323", "SP", "225125", "Clínica geral"))).Valor;
        Joana(a);
        var qualProfissional = (await PerguntarAsync(a, "pacientes do exemplo hoje"))!;
        qualProfissional.Pergunta.Should().Be("Qual profissional?");
        qualProfissional.Escolhas!.Select(e => e.Correcao.ProfissionalId).Should().BeEquivalentTo(new Guid?[] { c.Profissional, segundo });
        var doSegundo = (await PerguntarAsync(a, "pacientes do exemplo hoje", new CorrecaoDaPergunta(ProfissionalId: segundo)))!;
        doSegundo.Numero.Should().Be("Nenhum paciente");
        doSegundo.Profissionais!.Single(o => o.Atual).Rotulo.Should().Be("Dr. Exemplo Segundo", "o outro profissional fica a um clique");
    }

    [FatoComBanco]
    public async Task O_que_falta_receber_o_documento_e_o_recurso_respeitam_a_permissao()
    {
        var c = await BalcaoNoBancoTests.CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Renata Gestora", DoGestor);
        var devedor = await a.ContraparteAsync("Devedor Fictício");
        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, devedor, "Procedimento parcelado", null, await a.CategoriaAsync("1.01"), Hoje,
            [new ParcelaInformada(500m, new DateOnly(2026, 11, 5)), new ParcelaInformada(300m, new DateOnly(2026, 11, 25)), new ParcelaInformada(900m, new DateOnly(2026, 12, 20))]));

        var falta = (await PerguntarAsync(a, "quanto falta receber este mês"))!;
        var daTela = (await a.Servico<IConsultasDoFinanceiro>().ObterResumoAsync(NaturezaDoTitulo.Receber, 2026, 11)).EmAbertoNoMes;
        falta.Valor.Should().Be(daTela.Valor, "o mesmo 'em aberto no mês' de Contas a receber");
        falta.Valor.Should().BeGreaterThanOrEqualTo(800m).And.BeLessThan(1700m, "a parcela de dezembro não é deste mês");
        falta.Entendido.Should().Equal("Falta receber", "vence este mês, novembro");
        falta.Linhas!.Should().Contain(new LinhaDaResposta("1 já venceu", 500m.ToString("C2", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))));
        falta.Destino!.Tela.Should().Be(TelaDaResposta.ContasAReceber);
        (await PerguntarAsync(a, "quanto falta receber mês que vem"))!.Valor.Should().Be(900m);

        var recurso = (await PerguntarAsync(a, "desligar ditado por voz"))!;
        (recurso.Numero, recurso.Destino!.Tela, recurso.Destino.Rotulo).Should().Be(("Está ligado", TelaDaResposta.Recursos, "Desligar em O que a clínica usa"));
        (await PerguntarAsync(a, "ligar ditado por voz"))!.Numero.Should().Be("Já está ligado");
        (await PerguntarAsync(a, "atestado para paciente exemplo balcão"))!.Destino.Should().Be(new DestinoDaResposta(TelaDaResposta.Documentos, "Novo documento para Paciente Exemplo Balcão", PacienteId: c.Paciente));
        (await a.Servico<IServicoDePerguntas>().SugestoesAsync()).Should().HaveCountGreaterThanOrEqualTo(3).And.HaveCountLessThanOrEqualTo(5)
            .And.Contain("quanto falta receber este mês").And.Contain("horários livres de Exemplo amanhã");

        // A recepção recebe no balcão, mas não vê Contas a receber, não configura recurso e não emite documento.
        Joana(a);
        (await PerguntarAsync(a, "quanto falta receber este mês")).Should().BeNull("a recepção não vê o total financeiro que o perfil não libera");
        (await PerguntarAsync(a, "desligar ditado por voz")).Should().BeNull();
        (await PerguntarAsync(a, "atestado para paciente exemplo balcão")).Should().BeNull();
        (await a.Servico<IServicoDePerguntas>().SugestoesAsync()).Should().Equal("quanto recebi hoje", "quem faltou hoje", "horários livres de Exemplo amanhã");
    }
}
