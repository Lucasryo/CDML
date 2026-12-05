using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v111 (dono, 04/12/2026: "o que faltou no dia a dia"): o pop-out "Corrigir atendimento" do gerente e o "Marcar o dia como
/// atendido", sobre o motor e os dados fictícios da prévia. Sem motivo nada grava; com motivo, a fila muda.
/// </summary>
public class CorrecaoDoGerenteTelaTests : ContextoDasTelas
{
    private DateOnly Hoje => Services.GetRequiredService<IRelogio>().Hoje;

    private async Task<IReadOnlyList<AgendamentoNaTela>> FilaAsync() => (await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(Hoje)).Itens;

    [Fact]
    public async Task Sem_motivo_nao_corrige_e_com_motivo_o_marcado_vira_atendido_fora_do_sistema()
    {
        var alvo = (await FilaAsync()).First(a => a.Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado);
        var corrigidos = 0;
        var t = RenderComponent<CorrigirAtendimento>(p => p.Add(x => x.Agendamento, alvo).Add(x => x.OnCorrigido, () => corrigidos++));

        // Uma correção só possível já vem escolhida, com a frase do que acontece.
        t.Find("[data-o-que-acontece]").TextContent.Should().Contain("Fica como atendido");
        t.Find("[data-acao=corrigir]").TextContent.Should().Contain("Marcar como atendido fora do sistema");
        NaFila(t, () => t.Find("[data-acao=corrigir]").Click());
        Esperar(t, () => t.Markup.Contains("Diga o motivo da correção"));
        (await FilaAsync()).Single(a => a.AgendamentoId == alvo.AgendamentoId).Situacao.Should().Be(alvo.Situacao, "sem motivo nada grava");

        t.Find("#cg-motivo").Input("Evolução feita no papel");
        NaFila(t, () => t.Find("[data-acao=corrigir]").Click());
        Esperar(t, () => corrigidos == 1);
        (await FilaAsync()).Single(a => a.AgendamentoId == alvo.AgendamentoId).Situacao.Should().Be(SituacaoDoAgendamento.Atendido);
    }

    [Fact]
    public async Task Com_mais_de_uma_correcao_a_pessoa_escolhe_e_o_botao_espera_a_escolha()
    {
        var alvo = (await FilaAsync()).First(a => a.Situacao == SituacaoDoAgendamento.Chegou && !a.SemHorario);
        var corrigidos = 0;
        var t = RenderComponent<CorrigirAtendimento>(p => p.Add(x => x.Agendamento, alvo).Add(x => x.OnCorrigido, () => corrigidos++));

        t.FindAll("[data-grade-de-opcoes=cg-tipo] [data-valor]").Select(b => b.GetAttribute("data-valor")).Should()
            .Contain([nameof(TipoDeCorrecao.DesfazerChegada), nameof(TipoDeCorrecao.AtendidoForaDoSistema)]);
        t.Find("[data-acao=corrigir]").HasAttribute("disabled").Should().BeTrue("sem escolher o que corrigir não há o que confirmar");
        t.FindAll("#cg-motivo").Should().BeEmpty();

        NaFila(t, () => t.Find($"[data-valor={nameof(TipoDeCorrecao.DesfazerChegada)}]").Click());
        Esperar(t, () => t.FindAll("#cg-motivo").Count == 1);
        t.Find("#cg-motivo").Input("Chegada registrada na paciente errada");
        NaFila(t, () => t.Find("[data-acao=corrigir]").Click());
        Esperar(t, () => corrigidos == 1);
        (await FilaAsync()).Single(a => a.AgendamentoId == alvo.AgendamentoId).Situacao.Should().NotBe(SituacaoDoAgendamento.Chegou);
    }

    /// <summary>
    /// v113.3 (defeito da produção, 05/12/2026): o convênio sem ANS é particular pela tabela dele. A lista "Passa a ser" tira a forma
    /// de agora: para quem vai pela tabela do cartão, sai o cartão e fica o "Particular" (antes saía o "Particular" e ficava o cartão).
    /// </summary>
    [Fact]
    public async Task Na_troca_a_lista_tira_a_forma_de_agora_tambem_de_quem_vai_pela_tabela_do_convenio_sem_ANS()
    {
        var (cartao, operadora) = (Guid.NewGuid(), Guid.NewGuid());
        IReadOnlyList<ConvenioDaRecepcao> convenios = [new(cartao, "Cartão Fictício Mais", EhOperadoraAns: false), new(operadora, "Convênio Fictício Norte")];
        var chegou = (await FilaAsync())[0] with { Situacao = SituacaoDoAgendamento.Chegou, ConvenioId = null, TabelaDoConvenioId = null };

        List<string> Opcoes(AgendamentoNaTela alvo)
        {
            var t = RenderComponent<CorrigirAtendimento>(p => p.Add(x => x.Agendamento, alvo).Add(x => x.Convenios, convenios));
            NaFila(t, () => t.Find($"[data-valor={nameof(TipoDeCorrecao.TrocarConvenio)}]").Click());
            Esperar(t, () => t.FindAll("#cg-convenio").Count == 1);
            NaFila(t, () => t.Find("#cg-convenio").Click());
            Esperar(t, () => t.FindAll("[role=option]").Count > 0);
            return [.. t.FindAll("[role=option]").Select(o => o.TextContent)];
        }

        var doParticular = Opcoes(chegou);
        doParticular.Should().Contain(o => o.Contains("Cartão Fictício Mais")).And.Contain(o => o.Contains("Convênio Fictício Norte"))
            .And.NotContain(o => o.Contains("Particular") && !o.Contains("Cartão"), "já é particular");
        var doCartao = Opcoes(chegou with { AgendamentoId = Guid.NewGuid(), TabelaDoConvenioId = cartao });
        doCartao.Should().Contain(o => o.Contains("Particular"), "quem vai pela tabela do cartão pode voltar ao particular")
            .And.Contain(o => o.Contains("Convênio Fictício Norte")).And.NotContain(o => o.Contains("Cartão Fictício Mais"), "é a forma de agora");
    }

    [Fact]
    public async Task A_falta_de_hoje_nao_tem_correcao_de_gerente()
    {
        var modelo = (await FilaAsync())[0];
        var t = RenderComponent<CorrigirAtendimento>(p => p.Add(x => x.Agendamento, modelo with { Situacao = SituacaoDoAgendamento.Faltou }));
        t.Markup.Should().Contain("Nada a corrigir aqui");
        t.FindAll("[data-grade-de-opcoes]").Should().BeEmpty();
    }

    [Fact]
    public async Task O_dia_do_profissional_pede_motivo_confirma_e_marca_todos()
    {
        var perguntas = ResponderSimATudo();
        var fila = await FilaAsync();
        var pendentes = CorrecoesNaTela.PendentesDoDia(fila, Hoje);
        pendentes.Should().NotBeEmpty("a prévia tem horários por atender hoje");
        var (profissional, nome, horarios) = pendentes[0];
        var corrigidos = 0;
        var t = RenderComponent<CorrigirODia>(p => p.Add(x => x.Aberto, true).Add(x => x.Dia, Hoje).Add(x => x.Itens, fila).Add(x => x.OnCorrigido, () => corrigidos++));
        if (pendentes.Count > 1)
        {
            t.Find("[data-acao=marcar-o-dia]").HasAttribute("disabled").Should().BeTrue("com mais de um profissional, a pessoa escolhe");
            EscolherNoChip(t, "cd-profissional", nome);
        }

        Esperar(t, () => t.Find("[data-acao=marcar-o-dia]").TextContent.Contains(CorrecoesNaTela.QuantosHorarios(horarios)));
        NaFila(t, () => t.Find("[data-acao=marcar-o-dia]").Click());
        Esperar(t, () => t.Markup.Contains("Diga o motivo da correção"));
        perguntas.Should().BeEmpty("sem motivo não chega a perguntar");

        t.Find("#cd-motivo").Input("Dia atendido no papel: sistema fora do ar");
        NaFila(t, () => t.Find("[data-acao=marcar-o-dia]").Click());
        Esperar(t, () => perguntas.Count == 1);
        perguntas[0].Should().Contain(nome);
        Esperar(t, () => corrigidos == 1);
        CorrecoesNaTela.PendentesDoDia(await FilaAsync(), Hoje).Should().NotContain(p => p.ProfissionalId == profissional, "todos os horários dele foram marcados");
    }

    [Fact]
    public async Task O_atendido_por_engano_se_desfaz_pela_tela_e_quem_nunca_chegou_volta_a_marcado()
    {
        // v112. Um particular marcado vira atendido (fora do sistema) e, em seguida, o gerente desfaz pelo mesmo pop-out.
        var servico = Services.GetRequiredService<IAgendaNaTela>();
        var marcado = (await FilaAsync()).First(a => a.Particular && a.Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado);
        (await servico.CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.AtendidoForaDoSistema, marcado.AgendamentoId, "Atendido no papel"))).Ok.Should().BeTrue();
        var alvo = (await FilaAsync()).Single(a => a.AgendamentoId == marcado.AgendamentoId);
        alvo.Situacao.Should().Be(SituacaoDoAgendamento.Atendido);
        var corrigidos = 0;
        var t = RenderComponent<CorrigirAtendimento>(p => p.Add(x => x.Agendamento, alvo).Add(x => x.OnCorrigido, () => corrigidos++));

        t.FindAll("[data-grade-de-opcoes=cg-tipo] [data-valor]").Select(b => b.GetAttribute("data-valor")).Should().Contain(nameof(TipoDeCorrecao.DesfazerAtendido));
        NaFila(t, () => t.Find($"[data-valor={nameof(TipoDeCorrecao.DesfazerAtendido)}]").Click());
        Esperar(t, () => t.FindAll("#cg-motivo").Count == 1);
        t.Find("[data-o-que-acontece]").TextContent.Should().Contain("volta para a sala de espera").And.Contain("evolução finalizada");
        t.Find("[data-acao=corrigir]").TextContent.Should().Contain("Desfazer o atendido");
        NaFila(t, () => t.Find("[data-acao=corrigir]").Click());
        Esperar(t, () => t.Markup.Contains("Diga o motivo da correção"));
        (await FilaAsync()).Single(a => a.AgendamentoId == alvo.AgendamentoId).Situacao.Should().Be(SituacaoDoAgendamento.Atendido, "sem motivo nada grava");

        t.Find("#cg-motivo").Input("Marcado na paciente errada");
        NaFila(t, () => t.Find("[data-acao=corrigir]").Click());
        Esperar(t, () => corrigidos == 1);
        (await FilaAsync()).Single(a => a.AgendamentoId == alvo.AgendamentoId).Situacao.Should().Be(marcado.Situacao, "a chegada que o próprio 'fora do sistema' criou sai junto: volta a como estava");
    }

    [Fact]
    public void O_resumo_do_dia_conta_os_marcados_e_diz_quem_ficou_de_fora()
    {
        CorrecoesNaTela.DoDia(new DiaCorrigido(1, [])).Should().Be("1 marcado como atendido.");
        var comRecusa = CorrecoesNaTela.DoDia(new DiaCorrigido(3, ["09:00: O mês está fechado."]));
        comRecusa.Should().Be("3 marcados como atendidos. 1 ficou de fora: 09:00: O mês está fechado.");
        (CorrecoesNaTela.PedeAtencao(comRecusa), CorrecoesNaTela.PedeAtencao("2 marcados como atendidos.")).Should().Be((true, false));
    }
}
