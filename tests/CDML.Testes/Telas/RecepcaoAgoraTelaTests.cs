using Bunit;
using CDML.Aplicacao.Recepcao.Apoio;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v111 nas telas (bUnit; quinta, 12/11/2026, 10h): o cartão "Agora", a história do horário e o melhor horário do paciente. Os
/// componentes só desenham o que o serviço entrega: aqui o serviço é um dublê (a regra é provada em RegrasDoAgoraTests,
/// FrasesDaHistoriaTests e RegraDoMelhorHorarioTests, e no banco). No fim, as peças dentro das telas de verdade, na prévia.
/// </summary>
public class RecepcaoAgoraTelaTests : ContextoDasTelas
{
    private sealed class AgoraDeTeste(params AgoraDoInicio[] respostas) : IServicoDoAgora
    {
        public List<InicioDoAgora> Pedidos { get; } = [];
        public bool Falha { get; set; }

        public Task<AgoraDoInicio> LerAsync(InicioDoAgora inicio, CancellationToken ct = default)
        {
            Pedidos.Add(inicio);
            if (Falha) throw new InvalidOperationException("banco fora do ar (teste)");
            return Task.FromResult(respostas[Math.Min(Pedidos.Count, respostas.Length) - 1]);
        }
    }

    private sealed class HistoriaDeTeste(Func<Guid, IReadOnlyList<PassoDaHistoria>> ler) : IServicoDaHistoriaDoHorario
    {
        public List<Guid> Pedidos { get; } = [];

        public Task<IReadOnlyList<PassoDaHistoria>> LerAsync(Guid agendamentoId, CancellationToken ct = default)
        {
            Pedidos.Add(agendamentoId);
            return Task.FromResult(ler(agendamentoId));
        }
    }

    private sealed class MelhorHorarioDeTeste(PreferenciaDeHorario? preferencia) : IServicoDoMelhorHorario
    {
        public List<Guid> Pedidos { get; } = [];

        public Task<PreferenciaDeHorario?> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
        {
            Pedidos.Add(pacienteId);
            return Task.FromResult(preferencia);
        }
    }

    private static ItemDoAgora Item(string chave, int prioridade, string frase, string acao, string href, bool naTela = false) =>
        new(chave, prioridade, frase, acao, href, "Por que apareceu (teste).", naTela);

    private static readonly AgoraDoInicio Tres = new(true,
    [
        Item(RegrasDoAgora.ChegaramSemPagar, 20, "2 pacientes chegaram e ainda não pagaram", "Receber", "recepcao?ag=1"),
        Item(RegrasDoAgora.PedidosDoPortal, 30, "1 pedido do portal esperando há 3 h", "Responder", "recepcao/pedidos-do-portal"),
        Item(RegrasDoAgora.AmanhaSemConfirmar, 40, "4 pacientes de amanhã sem confirmação", "Confirmar", "recepcao/agenda?visao=acao"),
    ], Outras: 2);

    // ───────────── Agora ─────────────

    [Fact]
    public void Agora_mostra_cada_item_com_a_frase_e_o_botao_que_resolve_na_ordem_do_servico()
    {
        var servico = new AgoraDeTeste(Tres);
        Services.AddScoped<IServicoDoAgora>(_ => servico);
        var t = RenderComponent<AgoraNoInicio>(p => p.Add(x => x.Inicio, InicioDoAgora.Recepcao));
        Esperar(t, () => t.FindAll("[data-item-do-agora]").Count == 3);

        servico.Pedidos.Should().Equal([InicioDoAgora.Recepcao], "uma leitura só ao abrir");
        t.Find("[data-cartao-agora]").GetAttribute("data-cartao-agora").Should().Be("Recepcao");
        t.Find("h2").TextContent.Should().Be("Agora");
        t.FindAll("[data-item-do-agora]").Select(i => i.GetAttribute("data-item-do-agora")).Should().Equal(RegrasDoAgora.ChegaramSemPagar, RegrasDoAgora.PedidosDoPortal, RegrasDoAgora.AmanhaSemConfirmar);
        t.FindAll(".agora-cartao__frase").Select(f => f.TextContent).Should().Equal(Tres.Itens.Select(i => i.Frase));
        var botoes = t.FindAll("[data-item-do-agora] a.botao");
        botoes.Select(b => (b.TextContent.Trim(), b.GetAttribute("href"))).Should().Equal(("Receber", "recepcao?ag=1"), ("Responder", "recepcao/pedidos-do-portal"), ("Confirmar", "recepcao/agenda?visao=acao"));
        botoes.Select(b => b.GetAttribute("data-acao")).Should().Equal("agora-chegaram-sem-pagar", "agora-pedidos-do-portal", "agora-amanha-sem-confirmacao");
        t.FindAll(".botao--principal").Should().BeEmpty("o cartão não disputa a ação principal da tela");
        t.FindAll("[data-item-do-agora]").Should().OnlyContain(i => i.GetAttribute("title") == "Por que apareceu (teste).");
        t.Find("[data-outras-do-agora]").TextContent.Should().Be("e mais 2 pendências");
        t.FindAll("[data-tudo-em-dia]").Should().BeEmpty();
    }

    [Fact]
    public void Agora_sem_pendencia_diz_tudo_em_dia_e_sem_regra_que_valha_nao_desenha_nada()
    {
        Services.AddScoped<IServicoDoAgora>(_ => new AgoraDeTeste(new AgoraDoInicio(true, [])));
        var emDia = RenderComponent<AgoraNoInicio>(p => p.Add(x => x.Inicio, InicioDoAgora.Gestao));
        Esperar(emDia, () => emDia.FindAll("[data-tudo-em-dia]").Count == 1);
        emDia.Find("[data-tudo-em-dia]").TextContent.Should().Be("Tudo em dia.");
        emDia.FindAll("[data-item-do-agora], [data-outras-do-agora]").Should().BeEmpty();
    }

    [Fact]
    public void Agora_desligado_ou_sem_permissao_nao_desenha_nada()
    {
        var servico = new AgoraDeTeste(AgoraDoInicio.Nada);
        Services.AddScoped<IServicoDoAgora>(_ => servico);
        var t = RenderComponent<AgoraNoInicio>(p => p.Add(x => x.Inicio, InicioDoAgora.Recepcao));
        Esperar(t, () => servico.Pedidos.Count == 1);
        t.Markup.Trim().Should().BeEmpty();
    }

    [Fact]
    public void Agora_a_acao_da_propria_tela_chama_quem_hospeda_e_o_item_some_depois_de_resolvido()
    {
        var esperando = new AgoraDoInicio(true, [Item(RegrasDoAgora.PacientesEsperando, 10, "2 pacientes esperando", "Chamar próximo", "consultorio", naTela: true)]);
        var servico = new AgoraDeTeste(esperando, new AgoraDoInicio(true, []));
        Services.AddScoped<IServicoDoAgora>(_ => servico);
        var chamados = new List<string>();
        var t = RenderComponent<AgoraNoInicio>(p => p.Add(x => x.Inicio, InicioDoAgora.Consultorio).Add(x => x.AoAgir, chave => { chamados.Add(chave); return Task.CompletedTask; }));
        Esperar(t, () => t.FindAll("button[data-acao=agora-pacientes-esperando]").Count == 1);
        t.FindAll("a[data-acao=agora-pacientes-esperando]").Should().BeEmpty("com quem faça a ação na tela, o botão não navega");

        NaFila(t, () => t.Find("button[data-acao=agora-pacientes-esperando]").Click());
        Esperar(t, () => t.FindAll("[data-tudo-em-dia]").Count == 1);
        chamados.Should().Equal(RegrasDoAgora.PacientesEsperando);
        servico.Pedidos.Should().HaveCount(2, "depois de agir, relê");
    }

    [Fact]
    public void Agora_sem_quem_faca_a_acao_na_tela_o_botao_leva_ao_endereco()
    {
        Services.AddScoped<IServicoDoAgora>(_ => new AgoraDeTeste(new AgoraDoInicio(true, [Item(RegrasDoAgora.PacientesEsperando, 10, "1 paciente esperando", "Chamar próximo", "consultorio", naTela: true)])));
        var t = RenderComponent<AgoraNoInicio>(p => p.Add(x => x.Inicio, InicioDoAgora.Consultorio));
        Esperar(t, () => t.FindAll("[data-item-do-agora]").Count == 1);
        t.Find("a[data-acao=agora-pacientes-esperando]").GetAttribute("href").Should().Be("consultorio");
    }

    [Fact]
    public void Agora_que_nao_leu_diz_que_nao_leu_e_nao_derruba_a_tela()
    {
        Services.AddScoped<IServicoDoAgora>(_ => new AgoraDeTeste(Tres) { Falha = true });
        var t = RenderComponent<AgoraNoInicio>(p => p.Add(x => x.Inicio, InicioDoAgora.Recepcao));
        Esperar(t, () => t.FindAll("[data-falhou-o-agora]").Count == 1);
        t.FindAll("[data-cartao-agora]").Should().BeEmpty();
    }

    // ───────────── História do horário ─────────────

    private static readonly DateTimeOffset Dez = new(2026, 11, 12, 13, 0, 0, TimeSpan.Zero);   // 10:00 em Brasília

    private static List<PassoDaHistoria> Passos(int quantos) =>
        [.. Enumerable.Range(0, quantos).Select(i => new PassoDaHistoria(Dez.AddMinutes(-10 * i), "Joana Recepção", $"Passo fictício {quantos - i}", null, false, "agenda.contato"))];

    [Fact]
    public void Historia_mostra_frase_hora_e_pessoa_do_mais_recente_ao_mais_antigo_com_o_motivo_e_o_dinheiro_marcado()
    {
        var ag = Guid.NewGuid();
        IReadOnlyList<PassoDaHistoria> passos =
        [
            new(Dez, "Renata Gestora", "Recebido R$ 280,00 em PIX", null, true, "balcao.recebido"),
            new(Dez.AddMinutes(-8), "Joana Recepção", "Chegou (convênio trocado)", null, false, "recepcao.chegada"),
            new(Dez.AddDays(-1), "Joana Recepção", "Cancelado", "Paciente viajou", false, "agenda.cancelado"),
        ];
        Services.AddScoped<IServicoDaHistoriaDoHorario>(_ => new HistoriaDeTeste(_ => passos));
        var t = RenderComponent<HistoriaDoHorario>(p => p.Add(x => x.AgendamentoId, ag));
        Esperar(t, () => t.FindAll("[data-passo]").Count == 3);

        t.Find("[data-historia-do-horario]").GetAttribute("data-historia-do-horario").Should().Be(ag.ToString());
        t.Find("h3").TextContent.Should().Be("História do horário");
        t.FindAll("[data-passo]").Select(p => p.GetAttribute("data-passo")).Should().Equal("balcao.recebido", "recepcao.chegada", "agenda.cancelado");
        t.FindAll(".historia__frase").Select(f => f.TextContent).Should().Equal("Recebido R$ 280,00 em PIX", "Chegou (convênio trocado)", "Cancelado · Paciente viajou");
        t.FindAll("[data-quando-e-quem]").Select(f => f.TextContent).Should().Equal("12/11/2026 às 10:00 · Renata Gestora", "12/11/2026 às 09:52 · Joana Recepção", "11/11/2026 às 10:00 · Joana Recepção");
        t.FindAll("[data-dinheiro=sim]").Should().ContainSingle();
        t.FindAll("button, a, input").Should().BeEmpty("é leitura: nenhuma ação muda o horário daqui");
    }

    [Fact]
    public void Historia_longa_mostra_as_5_mais_recentes_e_o_resto_no_ver_tudo()
    {
        Services.AddScoped<IServicoDaHistoriaDoHorario>(_ => new HistoriaDeTeste(_ => Passos(7)));
        var t = RenderComponent<HistoriaDoHorario>(p => p.Add(x => x.AgendamentoId, Guid.NewGuid()));
        Esperar(t, () => t.FindAll("[data-passo]").Count == HistoriaDoHorario.Resumo);
        t.FindAll(".historia__frase")[0].TextContent.Should().Be("Passo fictício 7");
        t.Find("[data-acao=historia-toda]").TextContent.Trim().Should().Be("Ver tudo (7)");

        NaFila(t, () => t.Find("[data-acao=historia-toda]").Click());
        Esperar(t, () => t.FindAll("[data-passo]").Count == 7);
        t.FindAll("[data-acao=historia-toda]").Should().BeEmpty();
    }

    [Fact]
    public void Historia_sem_trilha_nao_desenha_nada_e_trocar_de_horario_ou_de_versao_rele()
    {
        var comTrilha = Guid.NewGuid();
        var semTrilha = Guid.NewGuid();
        var servico = new HistoriaDeTeste(id => id == comTrilha ? Passos(2) : []);
        Services.AddScoped<IServicoDaHistoriaDoHorario>(_ => servico);
        var t = RenderComponent<HistoriaDoHorario>(p => p.Add(x => x.AgendamentoId, semTrilha).Add(x => x.Versao, 1));
        Esperar(t, () => servico.Pedidos.Count == 1);
        t.Markup.Trim().Should().BeEmpty("sem trilha: não mostra");

        t.SetParametersAndRender(p => p.Add(x => x.AgendamentoId, comTrilha).Add(x => x.Versao, 1));
        Esperar(t, () => t.FindAll("[data-passo]").Count == 2);
        t.SetParametersAndRender(p => p.Add(x => x.AgendamentoId, comTrilha).Add(x => x.Versao, 1));
        servico.Pedidos.Should().Equal([semTrilha, comTrilha], "o mesmo horário na mesma versão não relê");
        t.SetParametersAndRender(p => p.Add(x => x.AgendamentoId, comTrilha).Add(x => x.Versao, 2));
        Esperar(t, () => servico.Pedidos.Count == 3);
    }

    // ───────────── Melhor horário para este paciente ─────────────

    private static readonly DateOnly Terca = new(2026, 11, 17);
    private static readonly TimeOnly[] Livres = [new(8, 0), new(9, 30), new(14, 0), new(16, 30)];

    private static PreferenciaDeHorario TercaDeManha() =>
        RegraDoMelhorHorario.Calcular(Enumerable.Range(0, 7).Select(i => new HorarioPassado(new DateOnly(2026, 11, 3).AddDays(-7 * i), new TimeOnly(9, 0), i < 6))
            .Concat(Enumerable.Range(0, 3).Select(i => new HorarioPassado(new DateOnly(2026, 11, 6).AddDays(-7 * i), new TimeOnly(15, 0), i == 0))))!;

    private IRenderedComponent<MelhorHorarioDoPaciente> AbrirMelhorHorario(Guid? paciente, Guid? profissional, DateOnly dia) =>
        RenderComponent<MelhorHorarioDoPaciente>(p => p.Add(x => x.PacienteId, paciente).Add(x => x.ProfissionalId, profissional)
            .AddChildContent<EscolhaDeHorario>(e => e.Add(x => x.Id, "fa-quando").Add(x => x.Hoje, new DateOnly(2026, 11, 12)).Add(x => x.Dia, dia).Add(x => x.Horas, Livres)));

    [Fact]
    public void Melhor_horario_diz_a_frase_e_marca_os_livres_do_periodo_sem_tirar_nenhum_horario()
    {
        var servico = new MelhorHorarioDeTeste(TercaDeManha());
        Services.AddScoped<IServicoDoMelhorHorario>(_ => servico);
        var paciente = Guid.NewGuid();
        var t = AbrirMelhorHorario(paciente, Guid.NewGuid(), Terca);
        Esperar(t, () => t.FindAll("[data-melhor-horario]").Count == 1);

        servico.Pedidos.Should().Equal(paciente);
        t.Find("[data-melhor-horario]").TextContent.Should().Be("Costuma vir às terças de manhã (veio 6 de 7 vezes); nas sextas à tarde faltou 2 de 3.");
        t.Find("[data-melhor-horario]").GetAttribute("title").Should().Contain("É só uma sugestão");
        t.FindAll(".hora--prefere").Select(h => h.GetAttribute("data-hora-livre")).Should().Equal("08:00", "09:30");
        t.FindAll(".hora--prefere").Should().OnlyContain(h => h.GetAttribute("aria-label")!.EndsWith(MelhorHorarioDoPaciente.Legenda, StringComparison.Ordinal), "estado nunca só por cor");
        t.Find("[data-legenda-prefere]").TextContent.Should().Be(MelhorHorarioDoPaciente.Legenda);
        // LGPD, art. 20: só sugere. Todos os livres continuam na lista, clicáveis, na mesma ordem.
        t.FindAll("[data-hora-livre]").Select(h => h.GetAttribute("data-hora-livre")).Should().Equal("08:00", "09:30", "14:00", "16:30");
        t.FindAll("[data-hora-livre]").Should().OnlyContain(h => !h.HasAttribute("disabled") && h.GetAttribute("aria-disabled") == null);
    }

    [Fact]
    public void Melhor_horario_em_outro_dia_da_semana_fica_a_frase_e_nenhuma_marca()
    {
        Services.AddScoped<IServicoDoMelhorHorario>(_ => new MelhorHorarioDeTeste(TercaDeManha()));
        var t = AbrirMelhorHorario(Guid.NewGuid(), Guid.NewGuid(), Terca.AddDays(1));
        Esperar(t, () => t.FindAll("[data-melhor-horario]").Count == 1);
        t.FindAll(".hora--prefere, [data-legenda-prefere]").Should().BeEmpty();
        t.FindAll("[data-hora-livre]").Should().HaveCount(4);
    }

    [Fact]
    public void Melhor_horario_sem_historico_que_baste_nao_aparece_e_a_escolha_fica_como_era()
    {
        var servico = new MelhorHorarioDeTeste(null);
        Services.AddScoped<IServicoDoMelhorHorario>(_ => servico);
        var t = AbrirMelhorHorario(Guid.NewGuid(), Guid.NewGuid(), Terca);
        Esperar(t, () => servico.Pedidos.Count == 1);
        t.FindAll("[data-melhor-horario], .hora--prefere, [data-legenda-prefere]").Should().BeEmpty();
        t.FindAll("[data-hora-livre]").Should().HaveCount(4).And.OnlyContain(h => h.GetAttribute("aria-label") == null);
    }

    [Fact]
    public void Melhor_horario_so_le_depois_do_paciente_e_do_profissional()
    {
        var servico = new MelhorHorarioDeTeste(TercaDeManha());
        Services.AddScoped<IServicoDoMelhorHorario>(_ => servico);
        var paciente = Guid.NewGuid();
        var t = AbrirMelhorHorario(paciente, null, Terca);
        t.FindAll("[data-hora-livre]").Should().HaveCount(4);
        servico.Pedidos.Should().BeEmpty("sem profissional escolhido, não lê nem diz nada");
        t.FindAll("[data-melhor-horario], .hora--prefere").Should().BeEmpty();

        t.SetParametersAndRender(p => p.Add(x => x.ProfissionalId, Guid.NewGuid()));
        Esperar(t, () => t.FindAll(".hora--prefere").Count == 2);
        t.SetParametersAndRender(p => p.Add(x => x.ProfissionalId, Guid.NewGuid()));
        servico.Pedidos.Should().Equal([paciente], "trocar o profissional não relê: a preferência é do paciente");
    }

    [Fact]
    public void A_escolha_de_horario_sem_ninguem_em_volta_nao_muda()
    {
        var t = RenderComponent<EscolhaDeHorario>(e => e.Add(x => x.Id, "rm-quando").Add(x => x.Hoje, new DateOnly(2026, 11, 12)).Add(x => x.Dia, Terca).Add(x => x.Horas, Livres)
            .Add(x => x.Proxima, new TimeOnly(8, 0)));
        t.FindAll(".hora--prefere, [data-legenda-prefere]").Should().BeEmpty();
        t.Find("[data-hora-livre='08:00']").GetAttribute("aria-label").Should().Be("08:00, o próximo livre");
    }
}
