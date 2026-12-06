using Bunit;
using Bunit.TestDoubles;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using CDML.Web.Moldura;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Testes.Telas;

/// <summary>
/// Agenda por comando escrito, sobre a prévia (o motor de verdade com dados fictícios; hoje é quinta, 12/11/2026, 10h): a frase no
/// Ctrl K vira o cartão da agenda com a escolha no alto; a escolha abre o pop-out de sempre na Agenda, já preenchido, com o que veio
/// do comando para conferir e o que ficou em branco marcado. Nada se grava sem a pessoa: o desmarcar abre a confirmação de sempre.
/// </summary>
public class AgendaPorComandoTelaTests : ContextoDasTelas
{
    private const string Fluxo = "[data-fluxo=paciente-agendar]";
    private const string Frase = "marcar Marta Coelho amanhã 14h com Dra. Lívia";

    private sealed class SemAgendar : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Recepção Exemplo Sem Agendar";
        public bool Pode(string permissao) => permissao != P.Agendar;
    }

    private IRenderedComponent<Comando> Digitar(string frase)
    {
        var c = RenderComponent<Comando>(p => p.Add(x => x.Aberto, true));
        NaFila(c, () => c.Find(".comando__busca input").Input(frase));
        Esperar(c, () => c.FindAll("[data-lendo-agenda]").Count == 0 && (c.FindAll("[data-comando-da-agenda]").Count == 1 || c.FindAll("[data-comando-vazio]").Count == 1
            || c.FindAll("[data-comando-item]").Count > 0));
        return c;
    }

    /// <summary>O que o Ctrl K faz no clique: guarda o que é para conferir e leva ao endereço da escolha.</summary>
    private async Task<EscolhaDoComandoNaTela> EscolherAsync(string frase, int qual = 0)
    {
        var r = (await Services.GetRequiredService<IComandoDaAgendaNaTela>().ResolverAsync(frase))!;
        var e = r.Escolhas[qual];
        Services.GetRequiredService<ComandoDaAgendaPendente>().Guardar(e.Opcao.Preenchimento);
        Services.GetRequiredService<NavigationManager>().NavigateTo(e.Href);
        return e;
    }

    [Fact]
    public async Task Hora_ocupada_vem_como_aviso_em_texto_com_icone_e_os_livres_de_depois()
    {
        // Revisão de design v115: "14:00 ocupado" era o apoio cinza da escolha, só cor. Agora é aviso com ícone, dito também ao leitor de tela.
        var servico = Services.GetRequiredService<IComandoDaAgendaNaTela>();
        string? frase = null, ocupado = null;
        for (var h = 8; h <= 17 && frase is null; h++)
        {
            var tentativa = $"marcar Marta Coelho amanhã {h}h com Dra. Lívia";
            if ((await servico.ResolverAsync(tentativa))?.Escolhas is [var primeira, ..] && primeira.Opcao.Ocupado is { } o) (frase, ocupado) = (tentativa, o);
        }

        frase.Should().NotBeNull("a prévia tem horário tomado amanhã com a Dra. Lívia");
        ocupado.Should().MatchRegex(@"^\d{2}:00 ocupado · (livres depois: .+|sem outro livre nesse dia)$");
        var c = Digitar(frase!);
        var aviso = c.Find("[data-comando-da-agenda] [data-ocupado]");
        aviso.TextContent.Should().Be(ocupado, "o texto diz \"ocupado\" e a saída: não depende da cor");
        aviso.QuerySelector("svg, .icone").Should().NotBeNull("com o ícone de atenção ao lado");
        var item = c.Find("[data-comando-item=Agenda]");
        item.QuerySelector(".suave")?.TextContent.Should().NotContain("ocupado", "o apoio cinza fica com o nascimento");
        item.TextContent.Should().Contain($"Atenção: {ocupado}", "quem navega pela lista com leitor de tela ouve o aviso na própria escolha");
        c.Find("[data-status-da-agenda]").TextContent.Should().Contain($"Atenção: {ocupado}.");
    }

    [Fact]
    public async Task A_frase_de_marcar_traz_a_escolha_no_alto_e_o_Enter_leva_a_Agenda_guardando_o_que_conferir()
    {
        var marta = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Marta Coelho"))[0];
        var livia = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Single(p => p.Nome == "Dra. Lívia Moraes");
        var c = Digitar(Frase);

        c.Find("[data-comando-da-agenda]").GetAttribute("data-comando-da-agenda").Should().Be("Marcar");
        c.Find("[data-comando-da-agenda] [data-entendido]").TextContent.Should().Be("Marcar · Marta Coelho Dias · amanhã, 13/11, às 14:00 · Dra. Lívia Moraes");
        var item = c.FindAll("[data-comando-item=Agenda]").Should().ContainSingle().Subject;
        item.QuerySelector("span")!.TextContent.Should().Be("Marcar Marta Coelho Dias · amanhã, 13/11, às 14:00 · Dra. Lívia Moraes");
        var href = $"recepcao/agenda?acao=agendar&paciente={marta.PacienteId}&profissional={livia.ProfissionalId}&dia=2026-11-13&hora=14:00&comando=1";
        (item.NodeName, item.GetAttribute("href"), item.GetAttribute("aria-selected")).Should().Be(("A", href, "true"), "a escolha é a primeira da lista: Enter abre");
        c.FindAll("[data-resposta-do-comando]").Should().BeEmpty("uma porta por frase: o Pergunte não responde a de marcar");
        c.FindAll("[data-comando-vazio]").Should().BeEmpty();
        c.Find("[data-status-da-agenda]").TextContent.Should().Contain("1 escolha").And.Contain("Enter abre o pop-out preenchido");
        c.Find("[data-status-da-agenda]").GetAttribute("role").Should().Be("status");
        c.Find("[data-status-da-agenda]").Closest("[role=listbox]").Should().BeNull("a região de status fica fora do @if e da lista");
        var cartao = c.Find("[data-comando-da-agenda]");
        (cartao.GetAttribute("role"), cartao.GetAttribute("aria-label")).Should().Be(("group", "Agenda"), "dentro do listbox, a seção é um grupo");
        cartao.QuerySelectorAll("[role=status]").Should().BeEmpty("uma região só, a permanente do Comando");

        NaFila(c, () => c.Find(".comando").KeyDown(new KeyboardEventArgs { Key = "Enter" }));
        Services.GetRequiredService<FakeNavigationManager>().Uri.Should().EndWith(href);
        var guardado = Services.GetRequiredService<ComandoDaAgendaPendente>().Tomar(_ => true);
        guardado.Should().NotBeNull("o que é para conferir vai na memória do circuito, não no endereço");
        guardado!.PacienteId.Should().Be(marta.PacienteId);
        href.Should().NotContain("Marta", "o nome do paciente nunca vai no endereço");
    }

    [Fact]
    public async Task A_escolha_abre_o_guia_de_agendar_preenchido_com_o_que_veio_do_comando_para_conferir()
    {
        var marta = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Marta Coelho"))[0];
        await EscolherAsync(Frase);
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] [data-do-comando]").Count == 1);
        t.Find($"{Fluxo} [data-resumo-do-fluxo]").TextContent.Should().Contain(marta.Nome);
        t.Find("#fa-com").GetAttribute("data-valor").Should().StartWith("p:", "a profissional vem escolhida");
        t.Find("[data-escolha-de-horario=fa-quando] [data-dia-da-faixa][aria-pressed=true]").GetAttribute("data-dia-da-faixa").Should().Be("2026-11-13");
        var conferir = t.FindAll("[data-do-comando] li").Select(li => li.TextContent).ToList();
        conferir.Should().Contain(x => x.Contains("Paciente: Marta Coelho Dias", StringComparison.Ordinal) && x.Contains("de “Marta Coelho”", StringComparison.Ordinal));
        conferir.Should().Contain(x => x.Contains("Profissional: Dra. Lívia Moraes", StringComparison.Ordinal));
        conferir.Should().Contain(x => x.Contains("Quando: amanhã, 13/11, às 14:00", StringComparison.Ordinal) && x.Contains("de “amanhã 14h”", StringComparison.Ordinal));
        t.FindAll("[data-flutuante]").Select(f => f.GetAttribute("data-flutuante")).Should().NotContain("cancelar", "nada abriu por cima");
        Services.GetRequiredService<FakeNavigationManager>().Uri.Should().NotContain("comando=", "a ação vale uma vez: sai do endereço");
        Services.GetRequiredService<ComandoDaAgendaPendente>().Tomar(_ => true).Should().BeNull("tomado uma vez: o F5 não traz de novo");
    }

    [Fact]
    public async Task Sem_cadastro_o_guia_abre_no_passo_1_com_o_nome_buscado_e_o_pre_cadastro_a_mao()
    {
        await EscolherAsync("marcar Fulana Sem Cadastro amanhã 14h com Dra. Lívia");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='1'] #ep-busca").Count == 1 && t.FindAll("[data-do-comando]").Count == 1);
        t.Find("#ep-busca").GetAttribute("value").Should().Be("Fulana Sem Cadastro", "o nome da frase já vem buscado");
        Esperar(t, () => t.Markup.Contains("Ninguém com esse nome", StringComparison.Ordinal));
        t.FindAll("[data-acao=pre-cadastro]").Should().ContainSingle("o pré-cadastro rápido de sempre, a um clique");
        t.FindAll("[data-do-comando] [data-ok=false]").Select(li => li.TextContent).Should().Contain(x => x.Contains("Sem cadastro com “Fulana Sem Cadastro”", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Desmarcar_abre_a_confirmacao_de_sempre_com_o_horario_achado_e_nao_cancela_sozinho()
    {
        var amanha = new DateOnly(2026, 11, 13);
        var grade = await Services.GetRequiredService<IMarcacaoNaTela>().GradeDoDiaAsync(amanha, (Guid?)null);
        var marcado = grade.Colunas.SelectMany(c => c.Blocos).Select(b => b.Agendamento)
            .First(a => a.Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado && !a.SemHorario);
        var e = await EscolherAsync($"desmarcar {marcado.Paciente} de amanhã {marcado.Inicio:HH\\:mm}");
        e.Href.Should().Be($"recepcao/agenda?acao=cancelar&ag={marcado.AgendamentoId}&dia=2026-11-13&comando=1");

        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll("[data-flutuante=cancelar]").Count == 1);
        var dialogo = t.Find("[data-flutuante=cancelar]");
        dialogo.QuerySelector("[data-fluxo-conferidos]")!.TextContent.Should().Contain(marcado.Paciente).And.Contain(marcado.Profissional);
        t.Find("#ag-motivo").GetAttribute("value").Should().BeNullOrEmpty("o motivo é a pessoa que escreve: nada de palpite");
        (await Services.GetRequiredService<IMarcacaoNaTela>().GradeDoDiaAsync(amanha, (Guid?)null)).Colunas.SelectMany(c => c.Blocos)
            .Single(b => b.Agendamento.AgendamentoId == marcado.AgendamentoId).Agendamento.Situacao.Should().Be(marcado.Situacao, "abrir a confirmação não cancela");
    }

    [Fact]
    public async Task Remarcar_abre_o_guia_de_remarcar_no_dia_pedido_com_o_que_conferir()
    {
        var amanha = new DateOnly(2026, 11, 13);
        var marcado = (await Services.GetRequiredService<IMarcacaoNaTela>().GradeDoDiaAsync(amanha, (Guid?)null)).Colunas.SelectMany(c => c.Blocos).Select(b => b.Agendamento)
            .First(a => a.Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado && !a.SemHorario);
        var e = await EscolherAsync($"remarcar {marcado.Paciente} de amanhã {marcado.Inicio:HH\\:mm} para segunda");
        e.Href.Should().Be($"recepcao/agenda?acao=remarcar&ag={marcado.AgendamentoId}&dia=2026-11-13&novodia=2026-11-16&comando=1");

        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll("[data-fluxo=remarcar] [data-do-comando]").Count == 1);
        Esperar(t, () => t.FindAll("[data-escolha-de-horario=rm-quando] [data-dia-da-faixa][aria-pressed=true]").Count == 1);
        t.Find("[data-escolha-de-horario=rm-quando] [data-dia-da-faixa][aria-pressed=true]").GetAttribute("data-dia-da-faixa").Should().Be("2026-11-16", "o dia da frase, no lugar da sugestão");
        t.Find("[data-novo-horario]").TextContent.Should().EndWith("escolha a hora", "a frase não trouxe a hora: em branco, nada de palpite");
        t.Find("[data-fluxo=remarcar] [data-do-comando]").TextContent.Should().Contain(marcado.Paciente);
    }

    [Fact]
    public void Quem_nao_pode_marcar_nao_ve_o_cartao_da_agenda()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SemAgendar());
        var c = Digitar(Frase);
        c.FindAll("[data-comando-da-agenda]").Should().BeEmpty("a permissão é a do próprio ato: marcar");
        c.FindAll("[data-comando-item=Agenda]").Should().BeEmpty();
    }

    [Fact]
    public void Frase_com_o_que_falta_diz_o_que_fica_em_branco()
    {
        var c = Digitar("marcar Marta Coelho amanhã");
        c.Find("[data-comando-da-agenda] [data-entendido]").TextContent.Should().Be("Marcar · Marta Coelho Dias · amanhã, 13/11");
        c.FindAll("[data-problema-do-comando]").Select(p => p.TextContent).Should().Equal("Em branco, para escolher no pop-out: hora, profissional.");
        c.FindAll("[data-comando-item=Agenda]").Should().ContainSingle("mesmo incompleto, abre o pop-out para completar");

        var invalida = Digitar("marcar Marta Coelho 31/02 14h");
        invalida.FindAll("[data-problema-do-comando]").Select(p => p.TextContent).Should().Contain("“31/02” não é uma data: confira o dia.");
    }

    [Fact]
    public void Nome_que_casa_com_dois_pacientes_vira_uma_escolha_por_paciente_e_nunca_um_palpite()
    {
        var c = Digitar("marcar Helena Prado Nunes amanhã 14h com Dra. Lívia");
        c.Find("[data-comando-da-agenda] [data-entendido]").TextContent.Should().StartWith("Marcar · “Helena Prado Nunes”");
        c.FindAll("[data-comando-item=Agenda]").Should().HaveCount(2, "a prévia tem duas homônimas: a pessoa escolhe pela data de nascimento");
        c.FindAll("[data-comando-item=Agenda]").Should().OnlyContain(i => i.TextContent.Contains("nasc.", StringComparison.Ordinal));
    }
}
