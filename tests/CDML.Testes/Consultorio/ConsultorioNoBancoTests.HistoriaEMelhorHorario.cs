using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Apoio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// v111 sobre um PostgreSQL de verdade (dados fictícios; quinta, 12/11/2026, 10h), no cenário do consultório: a história do
/// horário lida da trilha (com o dinheiro só para quem vê o financeiro) e o melhor horário do paciente pelo histórico dele.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    [FatoComBanco]
    public async Task Historia_do_horario_conta_o_que_aconteceu_do_mais_recente_ao_mais_antigo_e_o_dinheiro_so_para_o_financeiro()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Recepcao(c);
        var agenda = a.Servico<IServicoDaAgenda>();
        var ag = (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(14, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        (await agenda.ConfirmarAsync(ag)).Sucesso.Should().BeTrue();
        (await agenda.RemarcarAsync(ag, Hoje, new TimeOnly(15, 0), false)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
        var recebido = await a.Servico<IServicoDoBalcao>().ReceberAsync(BalcaoNoBancoTests.Pagamento(ag, new ParteInformada(FormaNoBalcao.Dinheiro, 280m)));
        recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
        // Outro horário, para provar que a história é só a deste.
        (await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje.AddDays(1), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null))).Sucesso.Should().BeTrue();
        // Linhas de sistema no mesmo horário (o andamento da entrega do WhatsApp, o consumo de estoque): a história não as conta.
        // E um repasse gravado no horário: dinheiro, só para quem vê o financeiro.
        var trilha = a.Banco();
        foreach (var (acao, resumo) in new[] { ("whatsapp.status.entregue", "Entregue (teste)"), ("whatsapp.recebida", "Recebida (teste)"), ("whatsapp.interrompida", "Interrompida (teste)"),
            ("estoque.consumo", "Consumo fictício"), ("repasse.ajuste.devolucao", "Ajuste de repasse de R$ 50,00") })
        {
            trilha.Add(RegistroDeAuditoria.Novo(acao, nameof(Agendamento), ag, resumo, null, Autor.Sistema, a.Relogio.Agora.ToUniversalTime().AddMinutes(-30)));
        }

        await trilha.SaveChangesAsync();
        var gravado = await a.Banco().Set<RegistroDeAuditoria>().CountAsync();

        // A recepção (sem Financeiro.Ver): o que aconteceu e, M2 (v118), o recebimento que ela mesma faz no balcão, com forma e valor;
        // a conta (lançada, ajustada) e o repasse continuam só para quem vê o financeiro.
        var historia = await a.Servico<IServicoDaHistoriaDoHorario>().LerAsync(ag);
        historia.Where(p => p.Dinheiro).Select(p => p.Frase.Replace('\u00A0', ' ')).Should().Equal("Recebido R$ 280,00 em Dinheiro");
        historia.Select(p => p.Acao).Should().NotContain("repasse.ajuste.devolucao");
        string.Join(" ", historia.Select(p => p.Frase)).Should().NotContain("Conta a receber");
        var daRecepcao = historia.Where(p => !p.Dinheiro).ToList();
        daRecepcao.Select(p => p.Frase).Should().Equal(
            "Chegou",
            "Remarcado de 12/11/2026 às 14:00 para 12/11/2026 às 15:00",
            "Presença confirmada",
            "Marcado para 12/11/2026 às 14:00");
        daRecepcao.Should().OnlyContain(p => p.Quem == "Joana Recepção" && p.Quando == a.Relogio.Agora);
        string.Join(" ", daRecepcao.Select(p => p.Frase)).Should().NotContain("R$");

        // Quem vê o financeiro: os mesmos passos e mais a conta e o recebimento, com forma e valor.
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.Ver]);
        var doGestor = await a.Servico<IServicoDaHistoriaDoHorario>().LerAsync(ag);
        doGestor.Where(p => !p.Dinheiro).Select(p => p.Frase).Should().Equal(daRecepcao.Select(p => p.Frase));
        var dinheiro = doGestor.Where(p => p.Dinheiro).Select(p => p.Frase.Replace(' ', ' ')).ToList();
        dinheiro.Should().Contain("Recebido R$ 280,00 em Dinheiro").And.Contain("Conta a receber lançada: R$ 280,00");
        doGestor.Select(p => p.Acao).ToList().IndexOf("balcao.recebido").Should().BeLessThan(doGestor.Select(p => p.Acao).ToList().IndexOf("recepcao.chegada"), "o mais recente vem primeiro");
        doGestor.Should().ContainSingle(p => p.Acao == "repasse.ajuste.devolucao").Which.Should().Match<PassoDaHistoria>(p => p.Dinheiro && p.Frase == FrasesDaHistoria.GenericaDeDinheiro);
        doGestor.Should().NotContain(p => FrasesDaHistoria.EhDeSistema(p.Acao), "as linhas de sistema não entram na história");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync()).Should().Be(gravado, "a história é só leitura: ler não grava nada na trilha");

        // Sem ver a recepção, nada; horário sem trilha, nada; com o recurso desligado, nada.
        Dra(c);
        (await a.Servico<IServicoDaHistoriaDoHorario>().LerAsync(ag)).Should().BeEmpty("a médica não tem Recepcao.Ver");
        Recepcao(c);
        (await a.Servico<IServicoDaHistoriaDoHorario>().LerAsync(Guid.NewGuid())).Should().BeEmpty("horário sem trilha não tem história");
        await DesligarRecursoAsync(a, RecursosDaRecepcaoAgora.HistoriaDoHorario);
        (await a.Servico<IServicoDaHistoriaDoHorario>().LerAsync(ag)).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Melhor_horario_sai_do_historico_do_proprio_paciente_e_respeita_permissao_e_recurso()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var outroPaciente = await OutroPacienteAsync(a, "Hugo Exemplo Agora");
        var autor = new Autor(null, "Joana Recepção");
        var banco = a.Banco();

        // Lívia: 4 terças de manhã atendida; 2 sextas à tarde com falta e 1 atendida. Hugo: só 2 vindas (pouco para dizer algo).
        void Passado(Guid paciente, DateOnly dia, TimeOnly hora, bool veio)
        {
            var marcadoEm = new DateTimeOffset(dia.AddDays(-2).ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
            var noDia = new DateTimeOffset(dia.ToDateTime(hora), TimeSpan.Zero);
            var x = Agendamento.Marcar(paciente, c.Profissional, dia, hora, 30, TipoDeAgendamento.Consulta, null, false, null, null, autor, marcadoEm);
            if (veio)
            {
                x.RegistrarChegada(dia, autor, noDia);
                x.MarcarAtendido(autor, noDia.AddMinutes(30));
            }
            else
            {
                x.RegistrarFalta(autor, noDia.AddHours(1), dia.ToDateTime(hora).AddHours(1));
            }

            banco.Add(x);
        }

        var terca = new DateOnly(2026, 11, 3);
        var sexta = new DateOnly(2026, 11, 6);
        for (var i = 0; i < 4; i++) Passado(c.Paciente, terca.AddDays(-7 * i), new TimeOnly(9, 0), veio: true);
        for (var i = 0; i < 3; i++) Passado(c.Paciente, sexta.AddDays(-7 * i), new TimeOnly(15, 0), veio: i == 2);
        for (var i = 0; i < 2; i++) Passado(outroPaciente, terca.AddDays(-7 * i), new TimeOnly(9, 0), veio: true);
        await banco.SaveChangesAsync();

        Recepcao(c);
        var servico = a.Servico<IServicoDoMelhorHorario>();
        var p = (await servico.DoPacienteAsync(c.Paciente))!;
        p.Frase.Should().Be("Costuma vir às terças de manhã (veio 4 de 4 vezes); nas sextas à tarde faltou 2 de 3.");
        p.Prefere(new DateOnly(2026, 11, 17), new TimeOnly(8, 30)).Should().BeTrue();
        (await servico.DoPacienteAsync(outroPaciente)).Should().BeNull("2 vindas não bastam");

        Dra(c);
        (await a.Servico<IServicoDoMelhorHorario>().DoPacienteAsync(c.Paciente)).Should().BeNull("sem Recepcao.Ver, nada");
        Recepcao(c);
        await DesligarRecursoAsync(a, RecursosDaRecepcaoAgora.MelhorHorario);
        (await a.Servico<IServicoDoMelhorHorario>().DoPacienteAsync(c.Paciente)).Should().BeNull("recurso desligado");
    }
}
