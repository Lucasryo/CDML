using Bunit;
using CDML.Aplicacao.Crm;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using CDML.Web.Telas.Recepcao.Crm;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// O CRM na prévia (dados fictícios, envio simulado): a lista de relacionamento (sem funil) com as abas úteis, o contato no pop-out grande com a
/// linha do tempo, o "Novo contato" com os erros juntos, o pedido de confirmação que diz "simulado" e a aba CRM da ficha.
/// </summary>
public class CrmTelaTests : ContextoDasTelas
{
    public CrmTelaTests() => VerComoMaster();

    private IRenderedComponent<CrmDaClinica> Abrir()
    {
        var t = RenderComponent<CrmDaClinica>();
        Esperar(t, () => t.FindAll("tr[data-contato]").Count > 0);
        return t;
    }

    [Fact]
    public void A_lista_e_de_relacionamento_sem_funil_de_venda()
    {
        var t = Abrir();
        t.FindAll("[data-envio-simulado]").Should().ContainSingle("sem chave do WhatsApp, a tela diz que nada sai");
        var abas = t.FindAll("[role=tab]").Select(a => a.TextContent).ToList();
        abas.Select(x => new string(x.TakeWhile(ch => !char.IsAsciiDigit(ch)).ToArray()).Trim())
            .Should().Equal("Todos", "Aguardando confirmação", "Em retenção", "Sem consentimento");
        // A lista é paginada e vem pelo contato mais recente: o lead aparece pela busca.
        NaFila(t, () => t.Find("#crm-busca").Input("Helena Duarte"));
        Esperar(t, () => t.Markup.Contains("Helena Duarte Fictícia", StringComparison.Ordinal));
        t.Markup.Should().Contain("ainda não é paciente");
        NaFila(t, () => t.Find("#crm-busca").Input(""));
        Esperar(t, () => t.FindAll("tr[data-contato]").Count > 1);
        t.FindAll(".crm-etapa, [data-etapa], [data-mudar-etapa], [data-acao=funil], [data-acao=etapas]").Should().BeEmpty("dono, 21/11: relacionamento, não funil de venda");
        t.Markup.Should().NotContain("funil").And.NotContain("Etapas do funil");
        NaFila(t, () => t.FindAll("[role=tab]").First(a => a.TextContent.StartsWith("Sem consentimento", StringComparison.Ordinal)).Click());
        t.FindAll("tr[data-contato]").Should().NotBeEmpty("a prévia tem pacientes sem consentimento")
            .And.OnlyContain(l => l.QuerySelector("[data-consentimento=nao]") != null);
        NaFila(t, () => t.FindAll("[role=tab]").First(a => a.TextContent.StartsWith("Aguardando", StringComparison.Ordinal)).Click());
        t.FindAll("tr[data-contato]").Should().OnlyContain(l => l.QuerySelector("[data-aguardando]") != null);
    }

    [Fact]
    public void O_contato_abre_com_a_linha_do_tempo_e_a_ligacao_entra_nela()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("#crm-busca").Input("Beatriz Campos"));
        Esperar(t, () => t.FindAll("tr[data-contato]").Any(l => l.TextContent.Contains("Beatriz Campos Fictícia", StringComparison.Ordinal)));
        NaFila(t, () => t.FindAll("tr[data-contato]").First(l => l.TextContent.Contains("Beatriz Campos Fictícia", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-contato-crm] [data-linha-crm]").Count == 1);
        t.FindAll("[data-contato-crm] [data-etapa], [data-contato-crm] [data-mudar-etapa]").Should().BeEmpty("sem funil na cara");
        NaFila(t, () => t.Find("[data-campo-interacao]").Input("Ligou: quer dermatologia na sexta."));
        NaFila(t, () => t.Find("[data-acao=registrar-interacao]").Click());
        Esperar(t, () => t.Find("[data-linha-crm]").TextContent.Contains("Ligou: quer dermatologia na sexta.", StringComparison.Ordinal));
        t.Find("[data-linha-crm]").TextContent.Should().NotContain("Etapa:", "a mudança de etapa não aparece na linha do tempo");
    }

    [Fact]
    public void Novo_contato_mostra_os_erros_juntos_e_cria()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=novo-contato]").Click());
        Esperar(t, () => t.FindAll("#crm-nome").Count == 1);
        NaFila(t, () => t.Find("[data-acao=salvar-contato]").Click());
        Esperar(t, () => t.Markup.Contains("Escreva o nome do contato.", StringComparison.Ordinal));
        t.Markup.Should().Contain("Diga um telefone ou um e-mail");
        NaFila(t, () => t.Find("#crm-nome").Input("Caio Exemplo Fictício"));
        NaFila(t, () => t.Find("#crm-telefone").Input("(99) 99811-0099"));
        NaFila(t, () => t.Find("[data-acao=salvar-contato]").Click());
        Esperar(t, () => t.FindAll("#crm-nome").Count == 0);
        Esperar(t, () => t.Markup.Contains("Caio Exemplo Fictício", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_confirmacao_pedida_pela_tela_diz_simulado_e_a_ficha_tem_a_aba_CRM()
    {
        var crm = Services.GetRequiredService<ICrmNaTela>();
        var painel = await crm.PainelAsync();
        ContatoDetalhado? comConsulta = null;
        foreach (var c in painel.Contatos.Where(c => c.PacienteId is not null))
        {
            var d = await crm.ContatoAsync(c.Id);
            if (d!.Consultas.Any(x => x.PodePedirConfirmacao)) { comConsulta = d; break; }
        }

        comConsulta.Should().NotBeNull("a prévia tem paciente com consulta futura sem confirmação");
        var ag = comConsulta!.Consultas.First(x => x.PodePedirConfirmacao).AgendamentoId;
        var r = await crm.PedirConfirmacaoAsync(ag);
        r.Ok.Should().BeTrue(r.Mensagem);
        r.Mensagem.Should().Contain("simulado").And.Contain("nada saiu");

        var pid = comConsulta.Contato.PacienteId!.Value;
        Services.GetRequiredService<NavigationManager>().NavigateTo($"pacientes/{pid}?aba=crm");
        var f = RenderComponent<FichaCompleta>(x => x.Add(p => p.Id, pid));
        Esperar(f, () => f.FindAll("[data-crm-da-ficha] [data-linha-crm]").Count == 1);
        f.Find("[data-crm-da-ficha] [data-linha-crm]").TextContent.Should().Contain("Pedido de confirmação");
        f.Find("[data-crm-da-ficha] [data-consulta='" + ag + "'] [data-resposta]").Should().NotBeNull("pedida e sem resposta: a recepção registra a resposta");
        f.FindAll("[data-acao=ver-no-crm]").Should().ContainSingle();
    }
    [Fact]
    public async Task A_rodada_do_dia_le_a_mesma_confirmacao_da_agenda_e_confirma_pela_agenda()
    {
        var whats = Services.GetRequiredService<IWhatsAppNaTela>();
        var relogio = Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>();
        var dia = await whats.ConfirmacoesAsync(relogio.Hoje);
        var t = RenderComponent<RodadaDoDia>();
        Esperar(t, () => t.FindAll("tr[data-rodada]").Count == dia.Itens.Count && dia.Itens.Count > 0);
        t.Find("[data-rodada-numero=consultas]").TextContent.Should().Contain(dia.Itens.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        t.FindAll("tr[data-rodada] [data-acao]").Should().NotBeEmpty("cada linha com a ação da vez");

        // A ação da vez muda pelo estado (Avisar, Registrar consentimento…); "Marcar como confirmado" fica sempre no Mais ações da linha.
        var alvo = dia.Itens.First(h => h.SituacaoDoAgendamento == CDML.Dominio.Recepcao.SituacaoDoAgendamento.Agendado
            && h.Estado is not (CDML.Dominio.Recepcao.EstadoDaConfirmacao.PediuRemarcar or CDML.Dominio.Recepcao.EstadoDaConfirmacao.PediuCancelar));
        var id = alvo.AgendamentoId;
        // Confirmar pela agenda (o mesmo serviço que o botão e o Mais ações da linha chamam) e a Rodada, relida, mostra "Confirmado".
        (await Services.GetRequiredService<IAgendaNaTela>().ConfirmarAsync(id)).Ok.Should().BeTrue();
        NaFila(t, () => t.Find("[data-dia=hoje]").Click());
        Esperar(t, () => t.Find($"tr[data-rodada='{id}']").GetAttribute("data-estado") == "Confirmado");
        (await whats.ConfirmacoesAsync(relogio.Hoje)).Itens.Single(h => h.AgendamentoId == id).SituacaoDoAgendamento
            .Should().Be(CDML.Dominio.Recepcao.SituacaoDoAgendamento.Confirmado, "a rodada confirma NA agenda (uma verdade só)");
        t.FindAll("tr[data-rodada] [data-acao=registrar-consentimento], tr[data-rodada] [data-acao=avisar]").Should().NotBeEmpty(
            "quem está sem consentimento tem o atalho; quem pode receber tem o Avisar");
    }

    [Fact]
    public async Task O_crm_traz_o_whatsapp_da_agenda_e_a_ficha_mostra_a_retencao()
    {
        var crm = Services.GetRequiredService<ICrmNaTela>();
        var painel = await crm.PainelAsync();
        var comWhatsApp = false;
        foreach (var c in painel.Contatos.Where(c => c.PacienteId is not null))
        {
            if ((await crm.ContatoAsync(c.Id))!.Linha.Any(i => i.Autor == "WhatsApp")) { comWhatsApp = true; break; }
        }

        comWhatsApp.Should().BeTrue("as mensagens e respostas do WhatsApp da confirmação entram na linha do tempo do CRM");

        var retencao = await Services.GetRequiredService<IRetencaoNaTela>().PainelAsync(null);
        var paciente = retencao.Pacientes[0];
        Services.GetRequiredService<NavigationManager>().NavigateTo($"pacientes/{paciente.PacienteId}?aba=crm");
        var f = RenderComponent<FichaCompleta>(x => x.Add(p => p.Id, paciente.PacienteId));
        Esperar(f, () => f.FindAll("[data-selo-retencao]").Count == 1);
        f.Find("[data-selo-retencao]").TextContent.Should().Contain("Retenção ·").And.Contain("dias");
    }
}
