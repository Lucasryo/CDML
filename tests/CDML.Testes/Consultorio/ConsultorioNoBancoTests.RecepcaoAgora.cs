using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Apoio;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Acesso;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// v111, o cartão "Agora" sobre o motor e um PostgreSQL de verdade (dados fictícios; quinta, 12/11/2026, 10h). Mora nesta classe
/// para usar o mesmo cenário do consultório (profissional ligado ao usuário, tabela do particular, recepção e médica): a recepção
/// vê as 3 mais urgentes e cada uma some quando resolvida; o gestor vê conta e guia; a médica, quem espera e a evolução aberta.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private static Task<AgoraDoInicio> AgoraAsync(AmbienteComBanco a, InicioDoAgora inicio) => a.Servico<IServicoDoAgora>().LerAsync(inicio);

    private static async Task DesligarRecursoAsync(AmbienteComBanco a, string chave) =>
        await a.Usuario.ComAsync(PermissoesDoAcesso.ConfigurarRecursos, async () =>
            (await a.Servico<IAdministracaoDeRecursos>().MudarAsync(new MudancaPedida(chave, EscopoDoRecurso.Ambiente, "Production", false, "Teste da v111"))).Sucesso.Should().BeTrue());

    private static async Task<Guid> OutroPacienteAsync(AmbienteComBanco a, string nome) =>
        (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente(nome, null, new DateOnly(1985, 7, 9), null, SexoDoPaciente.Masculino, "(11) 90000-0009",
            null, null, null, false, false, false, null, null, null, null, null, null))).Valor;

    [FatoComBanco]
    public async Task Agora_da_recepcao_mostra_as_3_mais_urgentes_e_cada_uma_some_quando_resolvida()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Recepcao(c);
        var semPermissaoDeImprevisto = DaRecepcao;
        (await AgoraAsync(a, InicioDoAgora.Recepcao)).Should().Match<AgoraDoInicio>(x => x.Mostra && x.Itens.Count == 0, "nada pendente: Tudo em dia");

        // Amanhã sem confirmar; hoje chegou e não pagou; um pedido do portal há 3 h; e o outro médico com paciente às 10h30.
        var agenda = a.Servico<IServicoDaAgenda>();
        var amanha = (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje.AddDays(1), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        var chegou = await ChegouAsync(c, 11);
        var outroPaciente = await OutroPacienteAsync(a, "Hugo Exemplo Agora");
        (await agenda.MarcarAsync(new DadosDoAgendamento(outroPaciente, c.OutroProfissional, Hoje, new TimeOnly(10, 30), TipoDeAgendamento.Consulta, null))).Sucesso.Should().BeTrue();
        var banco = a.Banco();
        banco.Add(PedidoDeAgendamento.Criar(outroPaciente, c.Profissional, TipoDeAgendamento.Consulta, Hoje.AddDays(4), new TimeOnly(14, 0), 30, 24, "Portal do paciente",
            a.Relogio.Agora.AddHours(-3).ToUniversalTime()));
        await banco.SaveChangesAsync();

        var agora = await AgoraAsync(a, InicioDoAgora.Recepcao);
        agora.Itens.Select(i => (i.Chave, i.Frase, i.Acao)).Should().Equal(
            (RegrasDoAgora.ChegaramSemPagar, "1 paciente chegou e ainda não pagou", "Receber"),
            (RegrasDoAgora.PedidosDoPortal, "1 pedido do portal esperando há 3 h", "Responder"),
            (RegrasDoAgora.AmanhaSemConfirmar, "1 paciente de amanhã sem confirmação", "Confirmar"));
        agora.Itens[0].Href.Should().Be($"recepcao?ag={chegou}", "o botão abre quem não pagou");
        agora.Itens[2].Href.Should().Be("recepcao/agenda?dia=2026-11-13", "o Confirmar abre a agenda do próximo dia de atendimento, onde os não confirmados aparecem");
        agora.Outras.Should().Be(0);

        // 11h: o Dr. Bruno não chegou para o paciente das 10h30. Quem registra imprevisto vê o atraso em primeiro; a confirmação sai das 3.
        a.Relogio.Hora = new TimeOnly(11, 0);
        (await AgoraAsync(a, InicioDoAgora.Recepcao)).Itens.Select(i => i.Chave).Should().NotContain(RegrasDoAgora.ProfissionalAtrasado, "sem a permissão de registrar imprevisto");
        a.Usuario.Entrar("Joana Recepção", [.. semPermissaoDeImprevisto, PermissoesDaRecepcao.RegistrarImprevisto, PermissoesDaRecepcao.RegistrarPresencaDoProfissional]);
        agora = await AgoraAsync(a, InicioDoAgora.Recepcao);
        agora.Itens.Select(i => i.Chave).Should().Equal(RegrasDoAgora.ProfissionalAtrasado, RegrasDoAgora.ChegaramSemPagar, RegrasDoAgora.PedidosDoPortal);
        agora.Itens[0].Frase.Should().Be("Dr. Bruno Exemplo: 30 min de atraso");
        agora.Itens[2].Frase.Should().Be("1 pedido do portal esperando há 4 h");
        agora.Outras.Should().Be(1);

        // Resolver tira da lista: o médico chegou, a paciente pagou, o horário de amanhã foi confirmado.
        (await a.Servico<IServicoDaMesa>().RegistrarPresencaAsync(c.OutroProfissional, MovimentoDoProfissional.Chegou, null, null)).Sucesso.Should().BeTrue();
        (await AgoraAsync(a, InicioDoAgora.Recepcao)).Itens.Select(i => i.Chave).Should().Equal(RegrasDoAgora.ChegaramSemPagar, RegrasDoAgora.PedidosDoPortal, RegrasDoAgora.AmanhaSemConfirmar);
        var recebido = await a.Servico<IServicoDoBalcao>().ReceberAsync(BalcaoNoBancoTests.Pagamento(chegou, new ParteInformada(FormaNoBalcao.Dinheiro, 280m)));
        recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
        (await agenda.ConfirmarAsync(amanha)).Sucesso.Should().BeTrue();
        (await AgoraAsync(a, InicioDoAgora.Recepcao)).Itens.Select(i => i.Chave).Should().Equal(RegrasDoAgora.PedidosDoPortal);

        // Sem permissão de agir (só vê a recepção): nenhuma regra vale, o cartão não aparece. E a recepção não vê o cartão do gestor.
        a.Usuario.Entrar("Estagiária Exemplo", [PermissoesDaRecepcao.Ver]);
        (await AgoraAsync(a, InicioDoAgora.Recepcao)).Mostra.Should().BeFalse();
        Recepcao(c);
        (await AgoraAsync(a, InicioDoAgora.Gestao)).Mostra.Should().BeFalse();

        // O recurso da área desligado tira a regra dela; o do cartão desligado tira o cartão.
        await DesligarRecursoAsync(a, CatalogoDeRecursos.PedidoPeloPortal);
        (await AgoraAsync(a, InicioDoAgora.Recepcao)).Should().Match<AgoraDoInicio>(x => x.Mostra && x.Itens.Count == 0);
        await DesligarRecursoAsync(a, RecursosDaRecepcaoAgora.Agora);
        (await AgoraAsync(a, InicioDoAgora.Recepcao)).Mostra.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Agora_do_gestor_conta_o_atendido_sem_conta_e_a_guia_pendente()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Recepcao(c);
        // Um exame particular sem preço na tabela: atendido, fica sem conta. A consulta (R$ 280,00) tem a conta prevista e não entra.
        var agenda = a.Servico<IServicoDaAgenda>();
        var atendimento = a.Servico<IServicoDoAtendimento>();
        var exame = (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(11, 0), TipoDeAgendamento.Exame, null))).Valor!.AgendamentoId;
        var outroPaciente = await OutroPacienteAsync(a, "Hugo Exemplo Agora");
        var consulta = (await agenda.MarcarAsync(new DadosDoAgendamento(outroPaciente, c.Profissional, Hoje, new TimeOnly(11, 30), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        foreach (var id in new[] { exame, consulta })
        {
            (await atendimento.RegistrarChegadaAsync(id, new ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
            var atendido = await atendimento.MarcarAtendidoAsync(id);
            atendido.Sucesso.Should().BeTrue(atendido.Mensagem);
        }

        // Uma guia pendente (o estado que o motor grava quando o rascunho da guia não nasce), posta direto no banco.
        var banco = a.Banco();
        var comGuia = await banco.Set<Agendamento>().SingleAsync(x => x.Id == consulta);
        banco.Entry(comGuia).Property(x => x.Guia).CurrentValue = GuiaDoAtendimento.Pendente;
        await banco.SaveChangesAsync();

        a.Usuario.EntrarComoGestor();
        var agora = await AgoraAsync(a, InicioDoAgora.Gestao);
        agora.Itens.Select(i => (i.Chave, i.Frase, i.Href)).Should().Equal(
            (RegrasDoAgora.AtendidosSemConta, "1 atendido sem conta", "receber"),
            (RegrasDoAgora.GuiasPendentes, "1 guia pendente", "faturamento/atendimentos-sem-guia"));

        // Quem só fatura não vê a conta; o recurso das contas desligado tira a regra para todos.
        a.Usuario.Entrar("Faturista Exemplo", [CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Ver]);
        (await AgoraAsync(a, InicioDoAgora.Gestao)).Itens.Select(i => i.Chave).Should().Equal(RegrasDoAgora.GuiasPendentes);
        a.Usuario.EntrarComoGestor();
        await DesligarRecursoAsync(a, CatalogoDeRecursos.ContasAReceber);
        (await AgoraAsync(a, InicioDoAgora.Gestao)).Itens.Select(i => i.Chave).Should().Equal(RegrasDoAgora.GuiasPendentes);
    }

    [FatoComBanco]
    public async Task Agora_da_medica_diz_quem_espera_e_a_evolucao_de_ontem_sem_finalizar_e_so_a_dela()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        // Ontem (quarta, 11/11): a Dra. Ana abriu um atendimento e não finalizou.
        a.Relogio.Hoje = Hoje.AddDays(-1);
        Recepcao(c);
        var deOntem = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje.AddDays(-1), new TimeOnly(14, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        Dra(c);
        var aberto = await Atos(a).IniciarAsync(deOntem);
        aberto.Sucesso.Should().BeTrue(aberto.Mensagem);
        a.Relogio.Hoje = Hoje;

        // Hoje: um paciente dela chegou e espera.
        Recepcao(c);
        var outroPaciente = await OutroPacienteAsync(a, "Hugo Exemplo Agora");
        var hoje = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(outroPaciente, c.Profissional, Hoje, new TimeOnly(15, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(hoje, new ConferenciaDaChegada("(11) 90000-0009", null, null))).Sucesso.Should().BeTrue();
        (await AgoraAsync(a, InicioDoAgora.Consultorio)).Mostra.Should().BeFalse("a recepção não atende");

        Dra(c);
        var agora = await AgoraAsync(a, InicioDoAgora.Consultorio);
        agora.Itens.Select(i => (i.Chave, i.Frase, i.Acao, i.NaTela)).Should().Equal(
            (RegrasDoAgora.PacientesEsperando, "1 paciente esperando", "Chamar próximo", true),
            (RegrasDoAgora.EvolucoesSemFinalizar, "1 evolução de ontem sem finalizar", "Finalizar", false));
        agora.Itens[1].Href.Should().Be($"consultorio/atendimento/{aberto.Valor}");

        // O outro médico não vê o que é dela; quem tem a permissão mas não é profissional (a gestão) não vê o cartão.
        OutroDr(c);
        (await AgoraAsync(a, InicioDoAgora.Consultorio)).Should().Match<AgoraDoInicio>(x => x.Mostra && x.Itens.Count == 0, "nada dele pendente: Tudo em dia");
        Gerente(c);
        (await AgoraAsync(a, InicioDoAgora.Consultorio)).Mostra.Should().BeFalse();

        // Chamado o paciente ("Chamar próximo"), ele deixa de "esperar" mesmo antes de o atendimento abrir; a evolução de ontem
        // continua até finalizar.
        Dra(c);
        var chamado = await Atos(a).ChamarAsync(hoje, null);
        chamado.Sucesso.Should().BeTrue(chamado.Mensagem);
        (await AgoraAsync(a, InicioDoAgora.Consultorio)).Itens.Select(i => i.Chave).Should().Equal(RegrasDoAgora.EvolucoesSemFinalizar);
        (await Atos(a).IniciarAsync(hoje)).Sucesso.Should().BeTrue();
        (await AgoraAsync(a, InicioDoAgora.Consultorio)).Itens.Select(i => i.Chave).Should().Equal(RegrasDoAgora.EvolucoesSemFinalizar);
    }
}
