using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Retencao;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// A retenção sobre o motor e um PostgreSQL de verdade, com a porta do WhatsApp de mentira (nenhuma chamada à Meta): a lista da
/// regra, o convite um a um e em lote (só quem tem aceite; o duplo clique não manda dois), o envio desligado que não finge, a
/// resposta pelo webhook (quero agendar vira pedido; parar de receber tira de todas as regras), o "agendou depois" no resultado e
/// as permissões. Hoje é quinta, 12/11/2026, 10h. Dados fictícios.
/// </summary>
public class RetencaoNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static readonly string[] DaGerente =
    [
        PermissoesDaRetencao.Trabalhar, PermissoesDaRetencao.EnviarEmLote, PermissoesDaRetencao.Configurar, PermissoesDaRecepcao.Ver,
        PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda,
    ];

    private static readonly string[] DaRecepcao = [PermissoesDaRetencao.Trabalhar, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.Agendar];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Regra, Guid ComAceite, Guid ComAceite2, Guid SemAceite, Guid Recente);

    private static DadosDoPaciente Paciente(string nome, string cpf, string telefone, bool consente) =>
        new(nome, null, new DateOnly(1970, 3, 14), cpf, SexoDoPaciente.Feminino, telefone, null, null, null, consente, false, false,
            consente ? "Ficha assinada na recepção" : null, null, null, null, null, null);

    private static async Task<Cenario> CenarioAsync(bool ligar = true)
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(null, null, null, null, null, null,
            NomeDaClinica: "Clínica Exemplo"))).Sucesso.Should().BeTrue();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<CDML.Aplicacao.Faturamento.IServicoDeCadastrosDoFaturamento>()
            .CriarProfissionalAsync(new CDML.Aplicacao.Faturamento.DadosDoProfissional("Dra. Exemplo Volta", "CRM", "654399", "SP", "225125", "Clínica geral"));
        prof.Sucesso.Should().BeTrue(prof.Mensagem);
        a.Usuario.Entrar("Gerente Exemplo", DaGerente);
        var turnos = Enumerable.Range(1, 6).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof.Valor, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();

        var pacientes = a.Servico<IServicoDePacientes>();
        async Task<Guid> Novo(string nome, string cpf, string tel, bool consente)
        {
            var r = await pacientes.CadastrarAsync(Paciente(nome, RecepcaoNoBancoTests.Cpf(cpf), tel, consente));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor;
        }

        var com = await Novo("Maria Exemplo Volta", "518237466", "(11) 98765-4321", true);
        var com2 = await Novo("Sônia Exemplo Volta", "518237467", "(11) 98765-1212", true);
        var sem = await Novo("João Exemplo Sem", "518237468", "(11) 98765-1111", true);
        var recente = await Novo("Ana Exemplo Recente", "518237469", "(11) 98765-2222", true);

        // O passado: atendimentos de mais de um ano (e um recente), gravados direto (a agenda não marca no passado).
        await using (var banco = a.Banco())
        {
            void Atendido(Guid paciente, int diasAtras)
            {
                var dia = Hoje.AddDays(-diasAtras);
                var ag = Agendamento.Marcar(paciente, prof.Valor, dia, new TimeOnly(9, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, new Autor(null, "Joana"),
                    new DateTimeOffset(dia.AddDays(-7).ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(-3)));
                ag.RegistrarChegada(dia, new Autor(null, "Joana"), new DateTimeOffset(dia.ToDateTime(new TimeOnly(8, 50)), TimeSpan.FromHours(-3)));
                ag.MarcarAtendido(new Autor(null, "Joana"), new DateTimeOffset(dia.ToDateTime(new TimeOnly(9, 30)), TimeSpan.FromHours(-3)));
                banco.Add(ag);
            }

            Atendido(com, 400);
            Atendido(com2, 420);
            Atendido(sem, 380);
            Atendido(recente, 30);
            await banco.SaveChangesAsync();
        }

        var servico = a.Servico<IServicoDaRetencao>();
        (await servico.RegistrarAceiteAsync(com, true, "Ficha assinada (convites)")).Sucesso.Should().BeTrue();
        (await servico.RegistrarAceiteAsync(com2, true, "Ficha assinada (convites)")).Sucesso.Should().BeTrue();
        var regra = await servico.SalvarRegraAsync(null, new DadosDaRegraDeRetencao("Sem voltar há 1 ano", TipoDaRegraDeRetencao.SemVoltar, 365, null, null, null, null, null,
            PagamentoNaRetencao.Qualquer, null, ModeloDaRetencao.ConviteDeRetorno, 90, 30, Hoje.AddDays(-1), null));
        regra.Sucesso.Should().BeTrue(regra.Mensagem);
        if (ligar)
        {
            (await servico.SalvarEnvioAsync(true, 0.35m)).Sucesso.Should().BeTrue();
        }

        return new Cenario(a, prof.Valor, regra.Valor, com, com2, sem, recente);
    }

    [FatoComBanco]
    public async Task A_lista_traz_quem_nao_volta_e_o_lote_convida_so_quem_tem_aceite_uma_vez()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDaRetencao>();

        var painel = await servico.PainelAsync(null);
        painel.RegraId.Should().Be(c.Regra);
        painel.Pacientes.Select(p => p.PacienteId).Should().BeEquivalentTo([c.ComAceite, c.ComAceite2, c.SemAceite], "a Ana voltou há 30 dias");
        painel.Pacientes.Single(p => p.PacienteId == c.SemAceite).Canal.Should().Be(CanalDoConvite.SemAceiteDoConvite);
        painel.Envio.Ligado.Should().BeTrue();

        var previa = (await servico.PreviaDoLoteAsync(c.Regra, null)).Valor!;
        (previa.VaoReceber, previa.ParaConvidar, previa.CustoEstimado).Should().Be((2, 3, 0.70m));
        previa.NaoRecebem.Should().ContainSingle().Which.Should().Be(new ForaDoLote(CanalDoConvite.SemAceiteDoConvite, 1));
        previa.TextoDeExemplo.Should().Contain("Clínica Exemplo");

        // Duas pessoas clicam ao mesmo tempo (ou um duplo clique): só uma mensagem por paciente sai.
        var lotes = await Task.WhenAll(a.Servico<IServicoDaRetencao>().ConvidarAsync(c.Regra, previa.Pacientes),
            a.Servico<IServicoDaRetencao>().ConvidarAsync(c.Regra, previa.Pacientes));
        lotes.Should().OnlyContain(l => l.Sucesso);
        lotes.Sum(l => l.Valor!.Enviados).Should().Be(2);
        a.WhatsApp.Convites.Should().HaveCount(2, "o mesmo paciente não recebe duas vezes");
        var pedido = a.WhatsApp.Convites.Single(p => p.Para == "5511987654321");
        pedido.Convite.Should().Be(new ConviteNaMensagem("Maria", "Clínica Exemplo"));
        pedido.Modelo.Should().Be(ModeloDaRetencao.ConviteDeRetorno);

        (await a.Banco().Set<ConviteDeRetencao>().CountAsync()).Should().Be(2);
        (await a.Banco().Set<MensagemDeWhatsApp>().CountAsync(m => m.Finalidade == FinalidadeDaMensagem.ConviteDeRetencao)).Should().Be(2);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "retencao.convite.enviada")).Should().Be(2);

        // Dentro do intervalo, ninguém é convidado de novo; o sem aceite é pulado (nada sai).
        var deNovo = await servico.ConvidarAsync(c.Regra, [c.ComAceite, c.SemAceite]);
        (deNovo.Valor!.Enviados, deNovo.Valor.Pulados).Should().Be((0, 2));
        a.WhatsApp.Convites.Should().HaveCount(2);
        (await servico.PainelAsync(c.Regra)).Pacientes.Single(p => p.PacienteId == c.ComAceite).Estado.Should().Be(EstadoNaRetencao.Convidado);
    }

    [FatoComBanco]
    public async Task Envio_desligado_nao_finge_e_o_nao_sei_nunca_e_reenviado()
    {
        var c = await CenarioAsync(ligar: false);
        await using var a = c.A;
        var servico = a.Servico<IServicoDaRetencao>();

        var painel = await servico.PainelAsync(c.Regra);
        (painel.Envio.Ligado, painel.Envio.PorQueDesligado).Should().Match<(bool, string?)>(e => !e.Item1 && e.Item2!.Contains("direção"));
        var r = await servico.ConvidarAsync(c.Regra, [c.ComAceite]);
        r.Sucesso.Should().BeFalse();
        r.Mensagem.Should().Contain("desligados");
        (await servico.PreviaDoLoteAsync(c.Regra, null)).Valor!.Envio.Ligado.Should().BeFalse("a prévia prepara a lista e diz que nada sai");

        // Servidor desligado: mesmo com os convites ligados, nada sai.
        (await servico.SalvarEnvioAsync(true, null)).Sucesso.Should().BeTrue();
        a.WhatsApp.Modo = ModoDoEnvioDeWhatsApp.Desligado;
        (await servico.ConvidarAsync(c.Regra, [c.ComAceite])).Mensagem.Should().Contain("desligado neste servidor");
        a.WhatsApp.Convites.Should().BeEmpty();

        // Ligado, a Meta não responde: fica "sem confirmação" e não sai de novo.
        a.WhatsApp.Modo = ModoDoEnvioDeWhatsApp.CloudApi;
        a.WhatsApp.ResponderConvite = _ => new RespostaDoWhatsApp(DesfechoExterno.NaoSeSabe, null, "A Meta demorou demais para responder.");
        (await servico.ConvidarAsync(c.Regra, [c.ComAceite])).Valor!.NaoSeSabe.Should().Be(1);
        a.WhatsApp.ResponderConvite = _ => null;
        (await servico.ConvidarAsync(c.Regra, [c.ComAceite])).Valor!.Enviados.Should().Be(0);
        a.WhatsApp.Convites.Should().HaveCount(1, "o que não se sabe nunca é reenviado sozinho");
        (await a.Banco().Set<MensagemDeWhatsApp>().SingleAsync()).Situacao.Should().Be(SituacaoDaMensagem.SemConfirmacao);
    }

    [FatoComBanco]
    public async Task Resposta_pelo_webhook_vira_pedido_ou_tira_da_retencao_e_quem_agendou_conta_no_resultado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDaRetencao>();
        (await servico.ConvidarAsync(c.Regra, [c.ComAceite, c.ComAceite2])).Valor!.Enviados.Should().Be(2);
        var mensagens = await a.Banco().Set<MensagemDeWhatsApp>().ToListAsync();
        var daMaria = mensagens.Single(m => m.PacienteId == c.ComAceite).IdNaMeta!;
        var daSonia = mensagens.Single(m => m.PacienteId == c.ComAceite2).IdNaMeta!;
        var quando = new DateTimeOffset(Hoje.ToDateTime(new TimeOnly(11, 0)), TimeSpan.FromHours(-3));

        var webhook = a.Servico<ProcessadorDoWebhookDoWhatsApp>();
        var resumo = await webhook.ProcessarAsync(new LoteDoWebhookDoWhatsApp([], [
            new RecebidaDoWhatsApp("wamid.R1", "5511987654321", quando, TipoDaMensagemRecebida.Botao, "Quero agendar", daMaria),
            new RecebidaDoWhatsApp("wamid.R2", "5511987651212", quando, TipoDaMensagemRecebida.Botao, "Parar de receber", daSonia),
        ]));
        resumo.Pendencias.Should().Be(1, "só o \"Quero agendar\" pede a recepção");
        // A Meta reentrega o mesmo evento: nada muda.
        (await webhook.ProcessarAsync(new LoteDoWebhookDoWhatsApp([], [
            new RecebidaDoWhatsApp("wamid.R1", "5511987654321", quando, TipoDaMensagemRecebida.Botao, "Quero agendar", daMaria)]))).Repetidas.Should().Be(1);

        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var pedidos = await a.Servico<IServicoDoWhatsApp>().MensagensDosPacientesAsync();
        var pedido = pedidos.Single(p => p.Aberta);
        (pedido.PacienteId, pedido.Interpretacao, pedido.Convite, pedido.EhPedido).Should().Be((c.ComAceite, RespostaDoPaciente.QuerAgendar, "Sem voltar há 1 ano", false));
        (await a.Servico<IServicoDoWhatsApp>().PendentesAsync()).Should().Be(1, "vai para o sino");

        var painel = await a.Servico<IServicoDaRetencao>().PainelAsync(c.Regra);
        painel.Pacientes.Single(p => p.PacienteId == c.ComAceite).Estado.Should().Be(EstadoNaRetencao.QuerAgendar);
        painel.QueremAgendar.Should().Be(1);
        painel.Pacientes.Should().NotContain(p => p.PacienteId == c.ComAceite2);
        painel.Fora.Should().ContainEquivalentOf(new ForaDaLista(ForaDaRetencao.NaoRecebe, 1));
        var sonia = await a.Banco().Set<PreferenciaDeRetencao>().SingleAsync(p => p.Id == c.ComAceite2);
        (sonia.NaoRecebe, sonia.MotivoDeNaoReceber, sonia.NaoRecebePorNome).Should().Be((true, MotivoDeNaoReceber.PediuPeloWhatsApp, "Paciente, por WhatsApp"));

        // A recepção marca o horário: a Maria sai da lista (horário marcado) e conta como "voltou" no resultado.
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.ComAceite, c.Profissional, Hoje.AddDays(4), new TimeOnly(9, 0),
            TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        (await a.Servico<IServicoDaRetencao>().PainelAsync(c.Regra)).Pacientes.Should().NotContain(p => p.PacienteId == c.ComAceite);
        (await a.Servico<IServicoDoWhatsApp>().ResolverAsync(pedido.Id)).Sucesso.Should().BeTrue("a recepção fecha o pedido depois de marcar");

        var resultado = await a.Servico<IServicoDaRetencao>().ResultadoAsync(Hoje.AddDays(-30));
        var daRegra = resultado.Regras.Single();
        (daRegra.Convidados, daRegra.Responderam, daRegra.QueremAgendar, daRegra.SairamDaRetencao, daRegra.Agendaram, daRegra.Taxa).Should()
            .Be((2, 2, 1, 1, 1, 50m));
        daRegra.CustoEstimado.Should().Be(0.70m);
    }

    [FatoComBanco]
    public async Task Contato_dispensa_e_nao_receber_ficam_na_trilha_e_a_recepcao_nao_faz_lote_nem_regra()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var servico = a.Servico<IServicoDaRetencao>();

        (await servico.ConvidarAsync(c.Regra, [c.ComAceite, c.ComAceite2])).Motivo.Should().Be(MotivoDaFalha.SemPermissao, "lote é da gerência");
        (await servico.PreviaDoLoteAsync(c.Regra, null)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        (await servico.SalvarEnvioAsync(true, null)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        (await servico.ConvidarAsync(c.Regra, [c.ComAceite])).Valor!.Enviados.Should().Be(1, "um por vez, a recepção convida");

        var contato = await servico.RegistrarContatoAsync(c.Regra, c.SemAceite, MeioDoConvite.Telefone, RespostaAoConvite.AgoraNao, "Disse que liga no mês que vem");
        contato.Sucesso.Should().BeTrue(contato.Mensagem);
        (await servico.RegistrarContatoAsync(c.Regra, c.SemAceite, MeioDoConvite.Telefone, RespostaAoConvite.Nenhuma, " ")).Campo.Should().Be("resumo");
        (await a.Banco().Set<ContatoComPaciente>().CountAsync(x => x.PacienteId == c.SemAceite)).Should().Be(1, "o contato vai para a ficha");

        (await servico.DispensarAsync(c.Regra, c.ComAceite2, null, null)).Campo.Should().Be("motivo");
        (await servico.DispensarAsync(c.Regra, c.ComAceite2, "Fez em outra clínica", Hoje.AddDays(60))).Sucesso.Should().BeTrue();
        (await servico.NaoReceberMaisAsync(c.SemAceite, MotivoDeNaoReceber.PacientePediu, null)).Sucesso.Should().BeTrue();
        (await servico.NaoReceberMaisAsync(c.SemAceite, MotivoDeNaoReceber.PacientePediu, null)).Sucesso.Should().BeFalse("já estava fora");

        var painel = await servico.PainelAsync(c.Regra);
        painel.Pacientes.Select(p => p.PacienteId).Should().BeEquivalentTo([c.ComAceite]);
        painel.Fora.Select(f => f.Motivo).Should().BeEquivalentTo([ForaDaRetencao.NaoRecebe, ForaDaRetencao.Dispensado]);
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(x => x.Acao.StartsWith("retencao.")).Select(x => x.Acao).ToListAsync();
        trilha.Should().Contain(["retencao.regra-criada", "retencao.envio", "retencao.convite.enviada", "retencao.contato", "retencao.dispensa", "retencao.nao-receber"]);
    }

    [FatoComBanco]
    public async Task A_mescla_leva_o_nao_receber_para_o_cadastro_que_fica()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Gerente Exemplo", [.. DaGerente, PermissoesDaRecepcao.MesclarPacientes]);
        var duplicada = await a.Servico<IServicoDePacientes>().CadastrarAsync(Paciente("Maria Exemplo Volta", null!, "(11) 98765-4321", true) with { Cpf = null, ConfirmarHomonimo = true });
        duplicada.Sucesso.Should().BeTrue(duplicada.Mensagem);
        (await a.Servico<IServicoDaRetencao>().NaoReceberMaisAsync(duplicada.Valor, MotivoDeNaoReceber.PacientePediu, null)).Sucesso.Should().BeTrue();
        var mescla = await a.Servico<IServicoDeMescla>().MesclarAsync(c.ComAceite, duplicada.Valor, "Cadastrada duas vezes (teste)");
        mescla.Sucesso.Should().BeTrue(mescla.Mensagem);
        (await a.Banco().Set<PreferenciaDeRetencao>().SingleAsync(p => p.Id == c.ComAceite)).NaoRecebe.Should().BeTrue("o pedido da pessoa não se perde na mescla");
    }

    /// <summary>
    /// v114 (Bloco 2d): a regra "só convênio" com a assistência sem ANS acha quem foi atendido por ela (o horário vai pela tabela, com o
    /// ConvenioId nulo); antes, a assistência contava como particular e a regra não achava ninguém. Prova negativa: com o ConvenioId
    /// sozinho na leitura das visitas, a lista vem vazia.
    /// </summary>
    [FatoComBanco]
    public async Task A_regra_so_convenio_pela_assistencia_sem_ANS_acha_quem_foi_atendido_por_ela()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, .. DaGerente]);
        var categoria = await a.CategoriaAsync("1.01");
        var criada = await a.Servico<CDML.Aplicacao.Faturamento.IServicoDeConvenios>().CriarComCadastroAsync("Assistência Fictícia Volta", null,
            new CDML.Aplicacao.Faturamento.DadosDoConvenioDeFaturamento(Guid.Empty, "", categoria, EhOperadoraAns: false));
        criada.Sucesso.Should().BeTrue(criada.Mensagem);
        var assistencia = criada.Valor;
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(Paciente("Lia Exemplo Assistência", RecepcaoNoBancoTests.Cpf("518237470"), "(11) 98765-3333", true))).Valor;
        await using (var banco = a.Banco())
        {
            var dia = Hoje.AddDays(-400);
            var autor = new Autor(null, "Joana");
            var ag = Agendamento.Marcar(paciente, c.Profissional, dia, new TimeOnly(10, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, autor,
                new DateTimeOffset(dia.AddDays(-7).ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(-3)), tabelaDoConvenioId: assistencia);
            ag.RegistrarChegada(dia, autor, new DateTimeOffset(dia.ToDateTime(new TimeOnly(9, 50)), TimeSpan.FromHours(-3)));
            ag.MarcarAtendido(autor, new DateTimeOffset(dia.ToDateTime(new TimeOnly(10, 30)), TimeSpan.FromHours(-3)));
            banco.Add(ag);
            await banco.SaveChangesAsync();
        }

        var servico = a.Servico<IServicoDaRetencao>();
        var regra = await servico.SalvarRegraAsync(null, new DadosDaRegraDeRetencao("Assistência sem voltar há 1 ano", TipoDaRegraDeRetencao.SemVoltar, 365, null, null, null,
            null, null, PagamentoNaRetencao.Convenio, assistencia, ModeloDaRetencao.ConviteDeRetorno, 90, 30, Hoje.AddDays(-1), null));
        regra.Sucesso.Should().BeTrue(regra.Mensagem);

        (await servico.PainelAsync(regra.Valor)).Pacientes.Select(p => p.PacienteId).Should().Equal([paciente], "só quem foi pela assistência");
    }
}
