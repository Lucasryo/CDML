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
/// O CRM na prévia (dados fictícios, envio simulado). Desde 22/11/2026 a lista do CRM é Pacientes para voltar (o endereço antigo redireciona);
/// ficam a linha do tempo (no detalhe de Pacientes para voltar e na aba CRM da ficha), o pedido de confirmação que diz "simulado" e a Rodada do dia.
/// </summary>
public class CrmTelaTests : ContextoDasTelas
{
    public CrmTelaTests() => VerComoMaster();

    [Fact]
    public void O_endereco_antigo_do_crm_leva_a_pacientes_para_voltar()
    {
        // Dono, 22/11/2026: CRM + Retenção numa tela só. Link e favorito antigos chegam na tela nova, sem a lista de contatos.
        var nav = Services.GetRequiredService<NavigationManager>();
        var t = RenderComponent<CrmDaClinica>();
        nav.Uri.Should().EndWith("/" + CrmDaClinica.Destino);
        t.FindAll("tr[data-contato], [data-acao=novo-contato], [role=tab]").Should().BeEmpty("a lista de contatos e as abas do CRM saíram");
        t.Find("[data-acao=ir-para-voltar]").GetAttribute("href").Should().Be(CrmDaClinica.Destino, "se a navegação não andar, o link leva");
    }

    [Fact]
    public void O_historico_do_crm_aparece_no_detalhe_de_pacientes_para_voltar_e_a_ligacao_entra_nele()
    {
        var t = RenderComponent<Retencao>();
        Esperar(t, () => t.FindAll("tr[data-paciente]").Count > 0);
        NaFila(t, () => t.FindAll("tr[data-paciente]")[0].Click());
        Esperar(t, () => t.FindAll("[data-detalhe] [data-contato-crm]").Count == 1 || t.FindAll("[data-detalhe] [data-sem-historico]").Count == 1);
        t.FindAll("[data-detalhe] [data-contato-crm]").Should().ContainSingle("a linha do tempo é a mesma da ficha (uma fonte só)");
        NaFila(t, () => t.Find("[data-detalhe] [data-campo-interacao]").Input("Ligou: quer voltar em dezembro."));
        NaFila(t, () => t.Find("[data-detalhe] [data-acao=registrar-interacao]").Click());
        Esperar(t, () => t.Find("[data-detalhe] [data-contato-crm]").TextContent.Contains("Ligou: quer voltar em dezembro.", StringComparison.Ordinal));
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
        f.FindAll("[data-acao=ver-no-crm]").Should().BeEmpty("a lista do CRM saiu; com consulta marcada o paciente não está em Pacientes para voltar");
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
        f.Find("[data-acao=ver-para-voltar]").GetAttribute("href").Should().Contain("recepcao/retencao?regra=").And.Contain($"paciente={paciente.PacienteId}");
    }
}
