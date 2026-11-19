using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Previa;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// A tela de Cobrança sobre a ligação real e as classes reais da régua (prévia: portas em memória, dados fictícios).
/// Hoje: quinta, 12/11/2026. Tarefas de WhatsApp: Maria José Santos (no vencimento, sem e-mail autorizado) e Luciana
/// Pereira (20 dias depois). Avisos: Patrícia Lima Duarte (ligar, 30 dias) e Operadora Exemplo (convênio). Carlos Eduardo Silva
/// tem promessa até 19/11. João Vitor Costa pediu para não receber. O e-mail não está ligado.
/// </summary>
public class CobrancaTelaTests : ContextoDasTelas
{
    private IRenderedComponent<TelaDaRegua> Abrir(string aba)
    {
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo($"cobranca?aba={aba}");
        var t = RenderComponent<TelaDaRegua>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && !t.Markup.Contains("role=\"status\">Carregando", StringComparison.Ordinal));
        return t;
    }

    private static void Contem(IRenderedFragment t, string seletor, string texto)
        => Esperar(t, () => t.FindAll(seletor).Any(e => e.TextContent.Contains(texto, StringComparison.Ordinal)));

    private static void Escolher(IRenderedFragment t, string seletor, string rotulo)
    {
        var sel = t.Find(seletor);
        sel.Change(sel.QuerySelectorAll("option").First(o => o.TextContent.Contains(rotulo, StringComparison.Ordinal)).GetAttribute("value"));
    }

    private string UltimaNotificacao() => Services.GetRequiredService<Notificacoes>().Itens[^1].Texto;

    private static void AbrirDevedor(IRenderedFragment t, string nome)
    {
        t.FindAll("tbody tr").First(l => l.TextContent.Contains(nome, StringComparison.Ordinal)).Click();
        Esperar(t, () => t.FindAll("[data-historico]").Count == 1 && t.Find("[data-historico]").TextContent.Contains(nome, StringComparison.Ordinal));
    }

    [Fact]
    public void Email_nao_configurado_e_aviso_informativo_com_texto_verdadeiro_em_todas_as_abas()
    {
        foreach (var aba in new[] { "inadimplencia", "proximos", "tarefas", "etapas" })
        {
            var t = Abrir(aba);
            var aviso = t.Find("[data-pendencias] .aviso");
            aviso.ClassList.Should().NotContain(["aviso--atencao", "aviso--erro"], "e-mail não ligado só limita: aviso informativo, não erro");
            aviso.TextContent.Should().Contain("ficam registradas como não enviadas").And.NotContain("viram tarefa");
        }
    }

    [Fact]
    public void Sem_razao_social_cnpj_e_endereco_a_pendencia_aparece_em_todas_as_abas_com_o_atalho()
    {
        var mundo = Services.GetRequiredService<BancoDaPrevia>().Regua;
        mundo.Clinica.Dados = mundo.Clinica.Dados with { Cnpj = null, Endereco = null };

        foreach (var aba in new[] { "inadimplencia", "proximos", "tarefas", "etapas" })
        {
            var t = Abrir(aba);
            var atencao = t.Find("[data-pendencias] .aviso--atencao");
            atencao.TextContent.Should().Contain("CNPJ, endereço").And.Contain("nenhuma mensagem sai ao paciente");
            atencao.QuerySelector("a")!.GetAttribute("href").Should().Be("configuracao/integracoes");
        }
    }

    [Fact]
    public void Telefone_da_tarefa_aparece_mascarado_e_o_link_leva_o_numero_inteiro()
    {
        var t = Abrir("tarefas");

        var cartao = t.FindAll("[data-tarefa]").First(c => c.TextContent.Contains("Maria José Santos", StringComparison.Ordinal));
        cartao.QuerySelector("[data-telefone]")!.TextContent.Should().Be("(00) 9••••-1307");
        cartao.InnerHtml.Should().Contain("https://wa.me/5500900001307");
        cartao.TextContent.Should().Contain("Sem e-mail autorizado", "a tarefa diz por que virou WhatsApp");
    }

    [Fact]
    public void Nao_consegui_com_pediu_para_parar_tira_a_pessoa_da_regua()
    {
        var t = Abrir("tarefas");
        var cartao = t.FindAll("[data-tarefa]").First(c => c.TextContent.Contains("Luciana Pereira", StringComparison.Ordinal));
        cartao.QuerySelector("[data-acao=nao-conseguiu]")!.Click();

        Esperar(t, () => t.FindAll("#n-motivo").Count == 1);
        Escolher(t, "#n-motivo", MotivosDeNaoConseguiu.PediuParaNaoReceber);
        t.Find("[data-acao=salvar-nao-conseguiu]").Click();

        Esperar(t, () => t.FindAll("[data-tarefa]").Count == 1);
        UltimaNotificacao().Should().Contain("não manda mais mensagens");
        var painel = Abrir("inadimplencia");
        painel.FindAll("tbody tr").First(l => l.TextContent.Contains("Luciana Pereira", StringComparison.Ordinal)).TextContent.Should().Contain("Pediu para não receber");
    }

    [Fact]
    public void Avisos_para_a_equipe_aparecem_e_resolvido_tira_da_lista()
    {
        var t = Abrir("tarefas");

        t.FindAll("[data-aviso]").Should().HaveCount(2);
        t.Find("[data-avisos]").TextContent.Should().Contain("Ligar para Patrícia").And.Contain("Convênio em atraso: Operadora Exemplo");
        t.FindAll("[data-acao=resolver-aviso]")[0].Click();

        Esperar(t, () => t.FindAll("[data-aviso]").Count == 1);
        t.FindAll("[data-avisos] [data-estado=vazio]").Should().BeEmpty();

        // Sem aviso, a seção mostra o estado vazio (item 11 da auditoria de UX), não uma frase solta.
        t.FindAll("[data-acao=resolver-aviso]")[0].Click();
        Esperar(t, () => t.FindAll("[data-aviso]").Count == 0);
        t.Find("[data-avisos] [data-estado=vazio]").TextContent.Should().Contain("Nenhum aviso aberto");
    }

    [Fact]
    public void Emails_nao_configurados_mostram_a_contagem_e_o_reenvio_espera_o_email_ligar()
    {
        var t = Abrir("tarefas");

        t.Find("[data-emails]").TextContent.Should().Contain("registrados como não enviados").And.Contain("Ligue o e-mail em Integrações");
        t.Find("[data-acao=reenviar-nao-configurados]").HasAttribute("disabled").Should().BeTrue();
    }

    [Fact]
    public void Pausa_a_pedido_contestacao_e_encerrar_pausa_pelo_historico()
    {
        var t = Abrir("inadimplencia");
        AbrirDevedor(t, "Patrícia Lima Duarte");

        t.Find("[data-acao=contestacao]").Click();
        t.WaitForElement("#p-ate").Change("30/11/2026");
        t.Find("[data-acao=salvar-pausa]").Click();
        Esperar(t, () => UltimaNotificacao().Contains("pausada", StringComparison.Ordinal));

        AbrirDevedor(t, "Patrícia Lima Duarte");
        Contem(t, "[data-historico]", "Contestação do paciente");
        t.Find("[data-historico] [data-acao=encerrar-pausa]").Click();
        Esperar(t, () => UltimaNotificacao().StartsWith("Pausa encerrada", StringComparison.Ordinal));
    }

    [Fact]
    public void Pausa_mostra_o_selo_e_a_proxima_etapa_prevista_juntos()
    {
        var t = Abrir("inadimplencia");

        var carlos = t.FindAll("tbody tr").First(l => l.TextContent.Contains("Carlos Eduardo Silva", StringComparison.Ordinal)).QuerySelector("[data-proxima-etapa]")!;
        carlos.TextContent.Should().Contain("Pausada até 19 nov");
        carlos.TextContent.Should().Contain("A régua está desligada", "o motivo de não haver etapa aparece junto do selo da pausa");
    }

    [Fact]
    public void Nao_quer_receber_e_voltar_a_receber_pelo_historico()
    {
        var t = Abrir("inadimplencia");
        AbrirDevedor(t, "João Vitor Costa");

        t.Find("[data-historico] [data-acao=nao-quer-receber]").TextContent.Should().Be("Voltar a receber mensagens");
        t.Find("[data-historico] [data-acao=nao-quer-receber]").Click();

        Esperar(t, () => UltimaNotificacao().StartsWith("A régua volta a falar", StringComparison.Ordinal));
    }

    [Fact]
    public void Envio_manual_respeita_a_pausa_e_diz_o_motivo()
    {
        var t = Abrir("inadimplencia");
        AbrirDevedor(t, "Carlos Eduardo Silva");

        t.Find("[data-acao=enviar-agora]").Click();
        Contem(t, "#manual-etapa-erro", "Escolha a mensagem");
        Escolher(t, "#manual-etapa", "Segundo aviso");
        t.Find("[data-acao=enviar-agora]").Click();

        Esperar(t, () => UltimaNotificacao().Contains("pausada até 19/11/2026", StringComparison.Ordinal));
    }

    [Fact]
    public void Sem_permissao_a_tela_mostra_os_dados_mas_nao_os_botoes()
    {
        Services.AddScoped<CDML.Aplicacao.Portas.IUsuarioAtual>(_ => new SoLeitura());

        var tarefas = Abrir("tarefas");
        tarefas.FindAll("[data-tarefa]").Should().NotBeEmpty();
        tarefas.FindAll("[data-acao=marcar-enviada], [data-acao=resolver-aviso], [data-acao=promessa]").Should().BeEmpty();
        Abrir("etapas").FindAll("[data-acao=ligar-regua], [data-acao=editar-etapa], [data-acao=nova-etapa]").Should().BeEmpty();
    }

    [Fact]
    public void A_pagina_exige_a_permissao_da_regua()
    {
        typeof(TelaDaRegua).GetCustomAttributes(typeof(CDML.Web.Entrada.Sessao.ExigePermissaoAttribute), false)
            .Cast<CDML.Web.Entrada.Sessao.ExigePermissaoAttribute>().Single().Permissao.Should().Be(CDML.Aplicacao.Cobranca.PermissoesDaCobranca.EnviarManual);
    }

    private sealed class SoLeitura : CDML.Aplicacao.Portas.IUsuarioAtual
    {
        public Guid? Id => Guid.NewGuid();

        public string Nome => "Pessoa Fictícia Sem Ação";

        public bool Pode(string permissao) => false;
    }
}
