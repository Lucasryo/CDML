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
/// O CRM na prévia (dados fictícios, envio simulado): a lista com o funil na linha e as abas, o contato no pop-out grande com a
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
    public void A_lista_tem_o_funil_nas_abas_a_etapa_na_linha_e_o_aviso_do_simulado()
    {
        var t = Abrir();
        t.FindAll("[data-envio-simulado]").Should().ContainSingle("sem chave do WhatsApp, a tela diz que nada sai");
        t.FindAll("[role=tab]").Select(a => a.TextContent).Should().Contain(x => x.StartsWith("Todos", StringComparison.Ordinal))
            .And.Contain(x => x.StartsWith("Novo", StringComparison.Ordinal)).And.Contain(x => x.StartsWith("Agendado", StringComparison.Ordinal));
        t.Markup.Should().Contain("Helena Duarte Fictícia").And.Contain("ainda não é paciente");
        t.FindAll("tr[data-contato] .crm-etapa").Should().NotBeEmpty("a etapa vai na linha, com a barra de passos (sem kanban)");
        t.Markup.Should().NotContain("kanban");
    }

    [Fact]
    public void O_contato_abre_com_a_linha_do_tempo_e_a_ligacao_anda_a_etapa()
    {
        var t = Abrir();
        NaFila(t, () => t.FindAll("tr[data-contato]").First(l => l.TextContent.Contains("Beatriz Campos Fictícia", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-contato-crm] [data-linha-crm]").Count == 1);
        t.Find("[data-contato-crm] [data-etapa]").TextContent.Should().Be("Novo");
        NaFila(t, () => t.Find("[data-campo-interacao]").Input("Ligou: quer dermatologia na sexta."));
        NaFila(t, () => t.Find("[data-acao=registrar-interacao]").Click());
        Esperar(t, () => t.Find("[data-contato-crm] [data-etapa]").TextContent == "Contatado");
        t.Find("[data-linha-crm]").TextContent.Should().Contain("Ligou: quer dermatologia na sexta.");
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
}
