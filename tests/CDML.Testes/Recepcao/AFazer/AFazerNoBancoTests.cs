using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.AFazer;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Cob = CDML.Aplicacao.Cobranca.PermissoesDaCobranca;
using Pen = CDML.Aplicacao.Recepcao.PermissoesDasPendencias;
using Rec = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;
using T = CDML.Testes.Recepcao.TrocaDeAtendimentoNoBancoTests;

namespace CDML.Testes.Recepcao.AFazer;

/// <summary>
/// v115, o "A fazer agora" (docs/decisoes/acoes-sugeridas.md), num PostgreSQL de verdade com dados fictícios. Hoje é quinta,
/// 12/11/2026. Cada tipo de sugestão nasce do dado (e some quando o dado muda); adiar, dispensar e reabrir gravam a decisão e a
/// trilha no mesmo salvamento, com a permissão do PRÓPRIO ato. Prova negativa: sem a leitura de um tipo no serviço, o teste dele cai.
/// </summary>
public class AFazerNoBancoTests
{
    /// <summary>Os campos que a recusa aponta (vários de uma vez ou um só).</summary>
    private static IEnumerable<string> Campos(Resultado r) => r.Erros.Count > 0 ? r.Erros.Select(e => e.Campo) : r.Campo is { } c ? [c] : [];

    internal static Task<FilaDoAFazer> LerAsync(AmbienteComBanco a) => a.Servico<IServicoDoAFazer>().LerAsync();

    /// <summary>Marca um horário para ontem (quarta) e registra a falta hoje.</summary>
    internal static async Task<Guid> FaltouOntemAsync(T.Cenario c, Guid paciente)
    {
        var ontem = T.Hoje.AddDays(-1);
        c.A.Relogio.Hoje = ontem.AddDays(-1);
        var r = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, c.Profissional, ontem, new TimeOnly(9, 0),
            TipoDeAgendamento.Consulta, null, TipoDeAtendimentoId: c.Sem));
        c.A.Relogio.Hoje = T.Hoje;
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var falta = await c.A.Servico<IServicoDoAtendimento>().RegistrarFaltaAsync(r.Valor!.AgendamentoId);
        falta.Sucesso.Should().BeTrue(falta.Mensagem);
        return r.Valor.AgendamentoId;
    }

    [FatoComBanco]
    public async Task Quem_faltou_ontem_sem_outro_horario_vira_oferecer_novo_horario_e_sai_quando_marca_de_novo()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await FaltouOntemAsync(c, c.Paciente);

        var fila = await LerAsync(a);
        var s = fila.Itens.Should().ContainSingle(i => i.Tipo == TipoDeSugestao.Falta).Subject;
        (s.Chave, s.Quem, s.Acao, s.AgendamentoId, s.ProfissionalId).Should().Be((RegrasDoAFazer.ChaveDaFalta(ag), "Paciente Exemplo da Troca", "Oferecer novo horário", ag, c.Profissional));
        s.PorQue.Should().Be("Faltou ontem às 09:00 com Dra. Exemplo da Troca e não tem outro horário marcado.");
        s.Telefone.Should().Be("(11) 90000-0071");

        await T.MarcarAsync(c, T.Hoje.AddDays(6), 9, 0, c.Sem);
        (await LerAsync(a)).Itens.Should().NotContain(i => i.Tipo == TipoDeSugestao.Falta, "marcou de novo: a sugestão some sozinha");
    }

    [FatoComBanco]
    public async Task A_vaga_cancelada_que_combina_com_a_lista_de_espera_vira_oferecer_a_quem_espera_so_para_quem_cuida_da_lista()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var amanha = T.Hoje.AddDays(1);
        var ag = await T.MarcarAsync(c, amanha, 10, 0, c.Sem);
        (await a.Servico<IServicoDaAgenda>().CancelarAsync(ag, "Paciente viajou (fictício)")).Sucesso.Should().BeTrue();

        // Só a recepção (sem a lista de espera): o tipo não vale.
        (await LerAsync(a)).Tipos.Should().NotContain(TipoDeSugestao.Vaga);

        a.Usuario.Entrar("Joana Recepção", [.. T.DaRecepcao, Rec.ListaDeEspera], Guid.NewGuid());
        (await LerAsync(a)).Itens.Should().NotContain(i => i.Tipo == TipoDeSugestao.Vaga, "ninguém espera: nada a oferecer");
        var espera = await a.Servico<IServicoDaMarcacao>().IncluirNaEsperaAsync(new DadosDaEspera(c.Outro, c.Profissional, null, null, PeriodoDoDia.Qualquer, null, null,
            PrioridadeDaEspera.Normal, null));
        espera.Sucesso.Should().BeTrue(espera.Mensagem);

        var s = (await LerAsync(a)).Itens.Should().ContainSingle(i => i.Tipo == TipoDeSugestao.Vaga).Subject;
        (s.Quem, s.Acao, s.Data, s.Hora).Should().Be(("Outra Paciente Exemplo", "Oferecer a Outra", amanha, new TimeOnly(10, 0)));
        s.Chave.Should().Be(RegrasDoAFazer.ChaveDaVaga(new VagaPedida(c.Profissional, amanha, new TimeOnly(10, 0))));
        s.PorQue.Should().Be("O horário de amanhã às 10:00 com Dra. Exemplo da Troca vagou (cancelamento) e 1 pessoa da lista de espera combina.");

        await T.MarcarAsync(c, amanha, 10, 0, c.Sem, c.Paciente);
        (await LerAsync(a)).Itens.Should().NotContain(i => i.Tipo == TipoDeSugestao.Vaga, "o horário foi ocupado de novo");
    }

    [FatoComBanco]
    public async Task Amanha_sem_confirmacao_vira_um_item_so_com_os_horarios_e_a_mesma_conta_do_cartao_agora()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var sexta = T.Hoje.AddDays(1);
        await T.MarcarAsync(c, sexta, 9, 0, c.Sem);
        var confirmado = await T.MarcarAsync(c, sexta, 10, 0, c.Sem, c.Outro);
        await T.MarcarAsync(c, sexta, 11, 0, c.Sem, c.Outro);
        (await a.Servico<IServicoDaAgenda>().ConfirmarAsync(confirmado)).Sucesso.Should().BeTrue();

        var s = (await LerAsync(a)).Itens.Should().ContainSingle(i => i.Tipo == TipoDeSugestao.Confirmar).Subject;
        (s.Chave, s.Quem, s.Acao, s.Data).Should().Be(("confirmar:20261113", "2 pacientes", "Confirmar", sexta));
        s.PorQue.Should().Be("Horários de amanhã ainda sem confirmação de presença.");
        s.Lista.Should().Equal("09:00 · Paciente Exemplo da Troca · Dra. Exemplo da Troca", "11:00 · Outra Paciente Exemplo · Dra. Exemplo da Troca");
        (await a.Servico<IDadosDoFinanceiro>().ContarAsync(ServicoDoAFazer.SemConfirmacao(a.Servico<IDadosDoFinanceiro>(), sexta))).Should().Be(2);
    }

    [FatoComBanco]
    public async Task O_retorno_vencendo_sem_horario_vira_agendar_retorno_so_para_quem_pode_agendar()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Joana Recepção", [.. T.DaRecepcao, Pen.RetornosDevidos], Guid.NewGuid());
        var pedido = await a.Servico<IServicoDasPendencias>().PedirRetornoAsync(new PedidoDeRetorno(c.Paciente, c.Profissional, null, 2, null, null, c.Profissional));
        pedido.Sucesso.Should().BeTrue(pedido.Mensagem);

        (await LerAsync(a)).Itens.Should().NotContain(i => i.Tipo == TipoDeSugestao.Retorno, "no prazo (até 21/11), ainda não pede ação");

        a.Relogio.Hoje = new DateOnly(2026, 11, 16); // segunda: o prazo vence em 5 dias
        var s = (await LerAsync(a)).Itens.Should().ContainSingle(i => i.Tipo == TipoDeSugestao.Retorno).Subject;
        (s.Chave, s.Acao, s.Data, s.Retorno!.Estado).Should().Be((RegrasDoAFazer.ChaveDoRetorno(pedido.Valor), "Agendar retorno", new DateOnly(2026, 11, 21), EstadoDoRetorno.Vencendo));
        s.PorQue.Should().EndWith("o prazo vence em 21/11 e não há horário marcado.");

        a.Usuario.Entrar("Só Pendências", [Rec.Ver, Pen.RetornosDevidos], Guid.NewGuid());
        (await LerAsync(a)).Tipos.Should().NotContain(TipoDeSugestao.Retorno, "sem poder agendar, a ação não é dela (lição B19)");
    }

    [FatoComBanco]
    public async Task A_conta_vencida_sem_cobranca_em_andamento_vira_cobrar_com_o_valor_e_so_para_quem_cobra()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var regua = new CDML.Testes.Cobranca.Cenario();   // régua desligada: nenhum próximo passo
        var devedor = Guid.NewGuid();
        regua.Titulos.Parcelas.Add(CDML.Testes.Cobranca.Fabrica.Parcela(T.Hoje.AddDays(-42), 350m, devedor, "Devedor Exemplo Fictício"));
        regua.Titulos.Parcelas.Add(CDML.Testes.Cobranca.Fabrica.Parcela(T.Hoje.AddDays(-10), 90m, Guid.NewGuid(), "Outro Devedor Fictício"));
        ServicoDoAFazer Servico() => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Servico<ICalendarioDeDiasUteis>(),
            a.Servico<IConsultasDaAgenda>(), a.Servico<IServicoDasPendencias>(), a.Servico<IServicoDeRecursos>(),
            new ConsultasDaCobranca(regua.Repositorio, regua.Titulos, regua.Clinica, regua.Email, regua.Calendario, a.Relogio));

        (await Servico().LerAsync()).Tipos.Should().NotContain(TipoDeSugestao.Cobrar, "a recepção sem a permissão de cobrar não vê");

        a.Usuario.Entrar("Gestora Exemplo", [Cob.EnviarManual], Guid.NewGuid());
        var fila = await Servico().LerAsync();
        fila.Itens.Select(i => (i.Tipo, i.Quem, i.Valor, i.Urgencia)).Should().Equal(
            (TipoDeSugestao.Cobrar, "Devedor Exemplo Fictício", 350m, 35),
            (TipoDeSugestao.Cobrar, "Outro Devedor Fictício", 90m, 40));
        var s = fila.Itens[0];
        (s.Chave, s.DevedorId, s.Acao).Should().Be((RegrasDoAFazer.ChaveDoCobrar(devedor, T.Hoje.AddDays(-42)), devedor, "Cobrar"));
        s.PorQue.Should().StartWith("1 parcela vencida há 42 dias e a régua não tem próximo passo");
        fila.ACobrar.Should().Be(440m);
    }

    [FatoComBanco]
    public async Task Adiar_dispensar_e_reabrir_gravam_a_decisao_com_trilha_e_pedem_a_permissao_do_proprio_ato()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await FaltouOntemAsync(c, c.Paciente);
        var chave = RegrasDoAFazer.ChaveDaFalta(ag);
        var servico = a.Servico<IServicoDoAFazer>();

        // Adiar: data no passado recusa junto do campo; até sábado, sai da fila e vai para as deixadas.
        var passado = await servico.AdiarAsync(chave, T.Hoje, null);
        passado.Sucesso.Should().BeFalse();
        Campos(passado).Should().Equal("ate");
        (await servico.AdiarAsync(chave, T.Hoje.AddDays(2), "Paciente pediu para ligar no sábado")).Sucesso.Should().BeTrue();
        var fila = await LerAsync(a);
        fila.Itens.Should().NotContain(i => i.Chave == chave);
        var deixada = fila.Deixadas.Should().ContainSingle().Subject;
        (deixada.Decisao, deixada.Ate, deixada.Motivo, deixada.Por).Should().Be((DecisaoDaSugestao.Adiada, T.Hoje.AddDays(2), "Paciente pediu para ligar no sábado", "Joana Recepção"));
        var trilha = await T.TrilhaAsync(a, "sugestao.adiada");
        trilha.Should().ContainSingle().Which.Motivo.Should().Be("Paciente pediu para ligar no sábado");

        // Reabrir: volta para a fila; reabrir de novo recusa (já está na fila).
        a.Relogio.Hora = new TimeOnly(10, 5); // cada decisão no seu minuto: vale a mais recente
        (await servico.ReabrirAsync(chave)).Sucesso.Should().BeTrue();
        (await LerAsync(a)).Itens.Should().Contain(i => i.Chave == chave);
        (await servico.ReabrirAsync(chave)).Sucesso.Should().BeFalse();

        // Dispensar pede o motivo, junto do campo.
        var semMotivo = await servico.DispensarAsync(chave, "  ");
        semMotivo.Sucesso.Should().BeFalse();
        Campos(semMotivo).Should().Equal("motivo");

        // Sem a permissão de agendar, não se dispensa a sugestão de agendar (a permissão do ato, não a da tela).
        a.Usuario.Entrar("Só Vê", [Rec.Ver], Guid.NewGuid());
        var semPermissao = await servico.DispensarAsync(chave, "Tentativa sem permissão");
        (semPermissao.Sucesso, semPermissao.Motivo).Should().Be((false, MotivoDaFalha.SemPermissao));

        a.Usuario.Entrar("Joana Recepção", T.DaRecepcao, Guid.NewGuid());
        a.Relogio.Hora = new TimeOnly(10, 10);
        (await servico.DispensarAsync(chave, "Já remarcou por telefone em outra clínica")).Sucesso.Should().BeTrue();
        fila = await LerAsync(a);
        fila.Deixadas.Should().ContainSingle(d => d.Sugestao.Chave == chave && d.Decisao == DecisaoDaSugestao.Dispensada);
        (await T.TrilhaAsync(a, "sugestao.dispensada")).Should().ContainSingle();
        (await T.TrilhaAsync(a, "sugestao.reaberta")).Should().ContainSingle();
        (await a.Banco().Set<DecisaoSobreSugestao>().AsNoTracking().CountAsync(d => d.Chave == chave)).Should().Be(3, "nada se apaga: cada decisão é uma linha");

        // Chave que não é de sugestão recusa, sem gravar.
        (await servico.DispensarAsync("qualquer-coisa", "motivo")).Sucesso.Should().BeFalse();
    }
    /// <summary>
    /// v115, revisão de concorrência: duas pessoas com a mesma lista aberta. A Joana dispensa; a Carla, com a lista velha, tenta
    /// adiar a mesma sugestão: ouve quem já decidiu e o que fazer, e nada é gravado por cima. Prova negativa: sem reler a última
    /// decisão no serviço, o adiamento da Carla grava e desfaz a dispensa da Joana sem ninguém ver.
    /// </summary>
    [FatoComBanco]
    public async Task Decidir_com_a_lista_velha_nao_desfaz_a_decisao_de_outra_pessoa()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await FaltouOntemAsync(c, c.Paciente);
        var chave = RegrasDoAFazer.ChaveDaFalta(ag);
        var daCarla = a.Servico<IServicoDoAFazer>();
        (await daCarla.LerAsync()).Itens.Should().Contain(i => i.Chave == chave, "a Carla abriu a lista com a sugestão na fila");

        (await a.Servico<IServicoDoAFazer>().DispensarAsync(chave, "Já remarcou por telefone")).Sucesso.Should().BeTrue();

        a.Usuario.Entrar("Carla Recepção", T.DaRecepcao, Guid.NewGuid());
        a.Relogio.Hora = new TimeOnly(10, 5);
        var velha = await daCarla.AdiarAsync(chave, T.Hoje.AddDays(3), null);
        velha.Sucesso.Should().BeFalse();
        velha.Campo.Should().BeNull("sem campo, a frase aparece em cima também no passo de adiar");
        velha.Mensagem.Should().StartWith("Joana Recepção já dispensou esta sugestão.").And.Contain("Recarregue a lista");
        (await daCarla.DispensarAsync(chave, "Outro motivo")).Sucesso.Should().BeFalse("dispensar de novo também é decidir com a lista velha");
        var decisoes = await a.Banco().Set<DecisaoSobreSugestao>().AsNoTracking().Where(d => d.Chave == chave).ToListAsync();
        decisoes.Should().ContainSingle().Which.Decisao.Should().Be(DecisaoDaSugestao.Dispensada);

        // Reaberta, volta a valer decidir; o adiamento vencido também não segura (a sugestão voltou para a fila sozinha).
        (await daCarla.ReabrirAsync(chave)).Sucesso.Should().BeTrue();
        a.Relogio.Hora = new TimeOnly(10, 10);
        (await daCarla.AdiarAsync(chave, T.Hoje.AddDays(1), null)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = T.Hoje.AddDays(1);
        a.Relogio.Hora = new TimeOnly(9, 0);
        (await daCarla.DispensarAsync(chave, "Paciente mudou de cidade")).Sucesso.Should().BeTrue("o adiamento acabou hoje: a sugestão está na fila de novo");
    }
}
