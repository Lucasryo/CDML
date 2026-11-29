using AngleSharp.Dom;
using Bunit;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// A mesa da secretária na recepção do dia, sobre a prévia (o motor de verdade sobre dados fictícios; hoje é quinta,
/// 12/11/2026, 10h). Na prévia: a Dra. Lívia chegou às 07:48, o Dr. Caio está em pausa, a fisioterapeuta tem sessão desde as
/// 09:30 e ninguém registrou a chegada dela (atrasada sem aviso), e o Dr. Hélio avisou que não vem (um paciente cancelado, um
/// avisado, um sem resposta e dois sem decisão). A regra é do motor (MesaNoBancoTests, RegrasDaMesaTests); aqui, o que a tela
/// promete: o estado de cada um, o que pede ação, o fluxo do imprevisto inteiro.
/// </summary>
public class MesaDaSecretariaTelaTests : ContextoDasTelas
{
    /// <summary>A Mesa do dia (/recepcao/mesa; dono, 26/11/2026): os profissionais, a linha do tempo, os retornos e os avisos da mesa.</summary>
    private IRenderedComponent<RecepcaoDoDia> Abrir()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("recepcao/mesa");
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("#aba-profissionais").Count == 1 && t.FindAll("[data-profissional]").Count > 0);
        return t;
    }

    /// <summary>A lista da Recepção do dia (/recepcao).</summary>
    private IRenderedComponent<RecepcaoDoDia> AbrirLista()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("recepcao");
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        return t;
    }

    /// <summary>Os profissionais do dia são a vista inicial da Mesa do dia.</summary>
    private static void AbrirProfissionais(IRenderedComponent<RecepcaoDoDia> t)
    {
        NaFila(t, () => t.Find("#aba-profissionais").Click());
        Esperar(t, () => t.FindAll("[data-profissional]").Count > 0);
    }

    private static IElement Linha(IRenderedFragment t, string nome) => t.FindAll("[data-profissional]").Single(l => l.TextContent.Contains(nome, StringComparison.Ordinal));

    private Notificacoes Notificacoes => Services.GetRequiredService<Notificacoes>();

    private void EsperarAviso(IRenderedFragment t, string comeco) =>
        Esperar(t, () => Notificacoes.Itens.Any(n => n.Texto.Contains(comeco, StringComparison.Ordinal)));

    [Fact]
    public void Mesa_mostra_cada_profissional_como_esta_e_o_que_pede_acao_vira_faixa()
    {
        var t = Abrir();
        t.Find("[data-faixa-profissional]").TextContent.Should().Contain("Fga. Marina Albuquerque Sampaio: 30 min de atraso, sem aviso: 1 paciente espera");
        t.Find("[data-faixa-imprevisto]").TextContent.Should().Contain("Dr. Hélio Prates: não vem hoje").And.Contain("4 de 5 pacientes sem decisão");
        t.FindAll("[data-alertas-da-mesa] .aviso--compacto").Should().HaveCount(2, "o que pede ação fica à vista, em faixas de uma linha (layout fixo)");
        t.FindAll(".botao--principal").Should().BeEmpty("a Mesa do dia não tem ação principal: o imprevisto abre pelo profissional");
        t.FindAll("tr[data-linha], [data-recepcao-lista]").Should().BeEmpty("a lista dos pacientes mora na Recepção do dia");

        AbrirProfissionais(t);
        t.FindAll("[data-faixa-profissional]").Should().ContainSingle("a faixa continua à vista em qualquer aba");
        t.Find("[data-area=profissionais]").ClassList.Should().Contain("area-fixa", "a lista dos profissionais rola por dentro: a janela não rola");
        Linha(t, "Dra. Lívia Moraes").QuerySelector("[data-selo-profissional]")!.TextContent.Should().Be("Chegou às 07:48");
        Linha(t, "Dr. Caio Bittencourt").QuerySelector("[data-selo-profissional]")!.TextContent.Should().StartWith("Em pausa desde");
        Linha(t, "Dr. Hélio Prates").GetAttribute("data-estado").Should().Be("NaoVem");
        var marina = Linha(t, "Fga. Marina Albuquerque Sampaio");
        (marina.GetAttribute("data-estado"), marina.HasAttribute("data-pede-acao")).Should().Be(("Atrasado", true), "a sessão das 09:30 começou e ninguém registrou a chegada");
        marina.QuerySelector("[data-esperando]")!.TextContent.Should().Be("1");

        // Na lista da Recepção do dia: o paciente vê o atraso do profissional, e o "Pede ação" resume a mesa.
        var lista = AbrirLista();
        lista.FindAll("[data-alertas-da-mesa]").Should().BeEmpty("as faixas da mesa saíram da lista (dono, 26/11: tudo num lugar só); o sino avisa");
        lista.FindAll("tr[data-linha] [data-selo-do-profissional]").Select(s => s.TextContent).Should().Contain("Profissional atrasado", "o paciente da fisioterapeuta vê o atraso dela");
        NaFila(lista, () => lista.Find("[data-acao=pede-acao]").Click());
        Esperar(lista, () => lista.FindAll("[data-agora-bloco=avisos]").Count == 1);
        lista.Find("[data-agora-bloco=avisos]").TextContent.Should().Contain("1 profissional atrasado sem aviso").And.Contain("4 pacientes afetados por imprevisto sem decisão");
        lista.FindAll("tr[data-linha]").Where(l => !l.TextContent.Contains("Particular", StringComparison.Ordinal))
            .All(l => !l.TextContent.Contains("R$", StringComparison.Ordinal)).Should().BeTrue("convênio nunca mostra valor (dono, 20/11: só o particular mostra o a receber)");

    }

    [Fact]
    public void O_menu_troca_a_lista_pela_mesa_sem_recriar_a_tela()
    {
        var t = AbrirLista();
        var nav = Services.GetRequiredService<NavigationManager>();
        NaFila(t, () => nav.NavigateTo("recepcao/mesa"));
        Esperar(t, () => t.FindAll("#aba-profissionais").Count == 1);
        t.Find("h1").TextContent.Should().Be("Mesa do dia");
        t.FindAll("[data-recepcao-lista]").Should().BeEmpty("a mesma tela, agora na vista da mesa");
        NaFila(t, () => nav.NavigateTo("recepcao"));
        Esperar(t, () => t.FindAll("[data-recepcao-lista]").Count == 1);
        t.Find("h1").TextContent.Should().Be("Recepção");
    }

    [Fact]
    public void Chegada_do_profissional_se_registra_no_popout_e_a_faixa_some()
    {
        var t = Abrir();
        AbrirProfissionais(t);
        NaFila(t, () => Linha(t, "Fga. Marina Albuquerque Sampaio").QuerySelector(".mesa-prof__linha")!.Click());
        Esperar(t, () => t.FindAll("[data-pop-profissional]").Count == 1);
        t.Find("[data-pop-profissional] .botao--principal").TextContent.Should().Contain("Registrar chegada");

        NaFila(t, () => t.Find("[data-pop-profissional] input[type=time]").Input("25:99"));
        NaFila(t, () => t.Find("[data-acao=presenca-chegou]").Click());
        Esperar(t, () => t.FindAll("[data-pop-profissional] [data-erro-campo]").Count == 1);
        t.Find("[data-pop-profissional] [data-erro-campo]").TextContent.Should().Contain("Informe a hora como 08:15", "o erro diz o que fazer, junto do campo");

        NaFila(t, () => t.Find("[data-pop-profissional] input[type=time]").Input(""));
        NaFila(t, () => t.Find("[data-acao=presenca-chegou]").Click());
        EsperarAviso(t, "Fga. Marina Albuquerque Sampaio: chegou.");
        Esperar(t, () => Linha(t, "Fga. Marina").GetAttribute("data-estado") == "Presente");
        t.FindAll("[data-faixa-profissional]").Should().BeEmpty();
    }

    [Fact]
    public void Imprevisto_mostra_quem_e_afetado_antes_de_gravar_e_o_aviso_em_lote_mantem_o_horario()
    {
        var t = Abrir();
        AbrirProfissionais(t);
        NaFila(t, () => t.Find("[data-acao=imprevisto]").Click());
        Esperar(t, () => t.FindAll("[data-imprevisto-registro]").Count == 1);

        NaFila(t, () => t.Find("[data-acao=registrar-imprevisto]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=imprevisto] [data-erro-campo]").Count >= 2);
        t.Find("[data-flutuante=imprevisto]").TextContent.Should().Contain("Escolha o profissional.").And.Contain("Escolha o que aconteceu");

        var marina = t.FindAll("#im-profissional option").Single(o => o.TextContent == "Fga. Marina Albuquerque Sampaio").GetAttribute("value")!;
        NaFila(t, () => t.Find("#im-profissional").Change(marina));
        NaFila(t, () => t.Find("[data-tipo=Atraso] input").Change("on"));
        Esperar(t, () => t.FindAll("#im-minutos").Count == 1);
        NaFila(t, () => t.Find("#im-minutos").Input("40"));
        Esperar(t, () => t.FindAll("[data-previsao] [data-afetado-previsto]").Count > 0);
        t.Find("[data-previsao]").TextContent.Should().Contain("3 pacientes afetados").And.Contain("Chegada prevista às 10:40").And.Contain("Já na sala de espera");

        NaFila(t, () => t.Find("[data-acao=registrar-imprevisto]").Click());
        EsperarAviso(t, "Imprevisto registrado");
        Esperar(t, () => t.FindAll("[data-afetados] tr[data-afetado]").Count == 3);
        t.Find("[data-flutuante=imprevisto] h2").TextContent.Should().Be("Fga. Marina Albuquerque Sampaio: vai atrasar 40 min (chega às 10:40)");
        t.FindAll("[data-flutuante=imprevisto] [data-trilha] .etapa").Should().HaveCount(4, "a Trilha viva diz em que pé o imprevisto está");

        NaFila(t, () => t.Find("[data-acao=avisar]").Click());
        Esperar(t, () => t.FindAll("[data-sub=avisar]").Count == 1);
        t.Find("[data-mensagem-desligada]").TextContent.Should().Contain("desligado", "nada sai sozinho: a recepção liga e registra");
        t.Find("[data-manter] input").HasAttribute("checked").Should().BeTrue("no atraso, o aviso já mantém o horário");
        NaFila(t, () => t.Find("[data-acao=confirmar-aviso]").Click());
        EsperarAviso(t, "3 pacientes avisados, ficam no horário.");
        Esperar(t, () => t.FindAll("[data-afetados] [data-decisao=Mantido]").Count == 3);
        t.FindAll("[data-faixa-imprevisto]").Should().ContainSingle("o atraso resolvido sai das faixas; fica só o do Dr. Hélio");
        Linha(t, "Fga. Marina").GetAttribute("data-estado").Should().Be("AvisouAtraso");
    }

    [Fact]
    public void Remarcar_em_lote_mostra_a_proposta_e_marca_so_o_que_a_pessoa_confirmar()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-faixa-imprevisto] [data-acao=resolver-imprevisto]").Click());
        Esperar(t, () => t.FindAll("[data-afetados] tr[data-afetado]").Count == 5);
        t.FindAll("[data-afetados] [data-marcar]").Should().HaveCount(4, "o cancelado já tem decisão e sai da escolha");
        t.FindAll("[data-afetados] [data-aviso]").Select(a => a.TextContent).Should().Contain(x => x.StartsWith("Sem resposta", StringComparison.Ordinal));

        NaFila(t, () => t.Find("[data-acao=remarcar]").Click());
        Esperar(t, () => t.FindAll("[data-propostas] tr[data-proposta]").Count == 4);
        // v95 (dono, adendo 3): "Outro profissional" é qualquer outro (sem especialidade); nunca o do imprevisto.
        t.Find("[data-propostas]").TextContent.Should().NotContain("Dr. Hélio", "o destino é outro profissional");
        var horarios = t.FindAll("[data-propostas] .num").Select(n => n.TextContent).ToList();
        horarios.Should().OnlyHaveUniqueItems("nenhum horário vai para dois pacientes");

        // Tira um da proposta: só três são remarcados.
        NaFila(t, () => t.FindAll("[data-propostas] input[type=checkbox]")[3].Change(false));
        Esperar(t, () => t.Find("[data-acao=confirmar-remarcacao]").TextContent.Contains("Remarcar 3", StringComparison.Ordinal));
        NaFila(t, () => t.Find("[data-acao=confirmar-remarcacao]").Click());
        EsperarAviso(t, "3 pacientes remarcados.");
        Esperar(t, () => t.FindAll("[data-afetados] [data-decisao=Remarcado]").Count == 3);
        t.FindAll("[data-afetados] [data-decisao=Pendente]").Should().ContainSingle("o que a pessoa tirou continua sem decisão");
        t.FindAll("[data-afetados] [data-decisao=Remarcado]").Should().OnlyContain(x => !x.TextContent.Contains("Dr. Hélio", StringComparison.Ordinal));
    }

    [Fact]
    public void Linha_do_tempo_mostra_cada_profissional_no_eixo_com_o_agora_e_os_livres()
    {
        var t = Abrir();
        NaFila(t, () => t.FindAll(".segmentado--abas [role=tab]").First(a => a.TextContent.StartsWith("Linha do tempo", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-linha-do-tempo] [data-raia]").Count > 0);
        t.FindAll("[data-raia]").Count.Should().Be(int.Parse(t.Find("#aba-profissionais .num").TextContent.Trim(), System.Globalization.CultureInfo.InvariantCulture), "uma raia por profissional do dia");
        t.Find("[data-area=linha]").ClassList.Should().Contain("area-fixa", "a linha do tempo rola por dentro: a janela não rola");
        t.FindAll("[data-agora-na-linha]").Should().NotBeEmpty("hoje, a linha do agora corta as raias");
        t.FindAll("[data-trecho=livre]").Should().NotBeEmpty("os buracos que podem receber encaixe");
        t.Find("[data-proxima-hora]").TextContent.Should().StartWith("Na próxima hora:");
        t.FindAll("[data-trecho=agendamento]").Should().OnlyContain(b => !string.IsNullOrEmpty(b.GetAttribute("aria-label")));
        // Do #66 (UX): bloco estreito não mostra "O…"; o nome fica na leitura do hover e do foco e no leitor de tela.
        t.FindAll("[data-trecho=agendamento]").Where(b => b.QuerySelector(".trecho__nome") is null)
            .Should().OnlyContain(b => !string.IsNullOrEmpty(b.GetAttribute("data-dica")), "o trecho estreito não mostra \"O…\": o nome fica na dica e no leitor de tela");
        t.FindAll("[data-trecho=agendamento] .trecho__nome").Should().OnlyContain(n => n.TextContent.Length > 1, "quando aparece, o nome é legível");

        var algum = t.FindAll("[data-trecho=agendamento]").First(b => b.GetAttribute("aria-label")!.Contains("Helena", StringComparison.Ordinal));
        NaFila(t, () => algum.Click());
        Services.GetRequiredService<NavigationManager>().Uri.Should().Contain("/recepcao?ag=", "o clique na linha do tempo abre o paciente na lista da Recepção do dia");
    }

    [Fact]
    public void Outro_dia_mostra_a_agenda_dos_profissionais_sem_registrar_presenca()
    {
        var t = Abrir();
        AbrirProfissionais(t);
        NaFila(t, () => t.Find("[data-acao=dia-seguinte]").Click());
        Esperar(t, () => t.Find("[data-dia]").TextContent.Contains("13", StringComparison.Ordinal) && t.FindAll("[data-profissional]").Count > 0);
        t.FindAll("[data-faixa-profissional]").Should().BeEmpty("atraso só existe hoje");
        NaFila(t, () => t.FindAll(".mesa-prof__linha")[0].Click());
        Esperar(t, () => t.FindAll("[data-pop-profissional]").Count == 1);
        t.FindAll("[data-pop-profissional] [data-acao^=presenca-]").Should().BeEmpty("a presença se registra no dia");
        NaFila(t, () => t.Find("[data-acao=dia-hoje]").Click());
        Esperar(t, () => t.FindAll("[data-faixa-profissional]").Count == 1);
    }
}
