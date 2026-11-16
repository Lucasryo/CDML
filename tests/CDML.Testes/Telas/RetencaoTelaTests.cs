using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Retencao;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Recepção › Retenção sobre a prévia (o motor de verdade sobre dados fictícios; hoje é quinta, 12/11/2026, 10h). As regras são do
/// motor (RegrasDaRetencaoTests, RetencaoNoBancoTests); aqui, o que a tela promete: o esqueleto da v6, quem pede ação primeiro, o
/// canal de cada paciente, o convite de um com a ação principal certa, o lote com a prévia e o "conferi" antes de enviar, o erro do
/// formulário da regra junto do campo, o envio desligado que não finge e a recepção sem lote nem configuração.
/// </summary>
public class RetencaoTelaTests : ContextoDasTelas
{
    private sealed class Recepcionista : IUsuarioAtual
    {
        private static readonly HashSet<string> Permissoes = [PermissoesDaRetencao.Trabalhar, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.Agendar];

        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Joana Matos";
        public bool Pode(string permissao) => Permissoes.Contains(permissao);
    }

    private IRenderedComponent<Retencao> Abrir()
    {
        var t = RenderComponent<Retencao>();
        Esperar(t, () => t.FindAll("tr[data-paciente]").Count > 0 && t.FindAll("[data-numero=voltaram] [data-conta]").Count == 1);
        return t;
    }

    private static void Escolher(IRenderedComponent<Retencao> t, string nome)
    {
        // A lista mostra 10 por página: acha a página do paciente e clica na linha dentro da fila (a troca de página redesenha).
        NaLista(t, "tr[data-paciente]", l => l.TextContent.Contains(nome, StringComparison.Ordinal));
        NaFila(t, () => t.FindAll("tr[data-paciente]").First(l => l.TextContent.Contains(nome, StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-detalhe]").Count == 1);
    }

    [Fact]
    public void Tem_o_esqueleto_da_v6_e_quem_quer_agendar_vem_primeiro_com_o_canal_de_cada_um()
    {
        var t = Abrir();
        t.Find("h1").TextContent.Should().Be("Retenção");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle("cada tela tem o seu \"?\"");
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Para convidar", "Querem agendar", "Convidados", "Voltaram");
        t.FindAll(".segmentado--abas [role=tab]").Should().HaveCount(2);
        t.FindAll("[data-envio-desligado]").Should().BeEmpty("a prévia simula o envio ligado");

        t.FindAll("tr[data-paciente]")[0].GetAttribute("data-estado").Should().Be("QuerAgendar", "o que pede ação vem primeiro");
        t.FindAll("tr[data-paciente]").Should().HaveCount(10, "a lista mostra 10 por página");
        var linhas = DeTodasAsPaginas(t, x => x.FindAll("tr[data-paciente]").Select(l => (Canal: l.GetAttribute("data-canal"), Estado: l.GetAttribute("data-estado"))));
        linhas.Should().HaveCount(TotalDaLista(t, "tr[data-paciente]"));
        linhas.Select(l => l.Canal).Should().Contain(["PodeReceber", "SemAceiteDoConvite", "SemCelular", "SemWhatsApp"]);
        linhas.Select(l => l.Estado).Should().Contain(["ParaConvidar", "Convidado", "AgoraNao"]);
        t.Find("[data-resumo-da-regra]").TextContent.Should().Contain("Sem atendimento há 365 dias");
        t.Find("[data-fora-da-lista]").TextContent.Should().Contain("não recebem convites").And.Contain("dispensados desta regra").And.Contain("já têm horário marcado");
        t.Markup.Should().NotContain("Paulo Henrique Viana", "falecimento tira de todas as regras");
    }

    [Fact]
    public void Convidar_um_paciente_e_a_acao_principal_e_ele_passa_a_convidado()
    {
        var t = Abrir();
        Escolher(t, "Amélia Torres Vianna");
        t.FindAll(".detalhe__pe .botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Convidar pelo WhatsApp");
        t.Find("[data-acao=agendar]").GetAttribute("href").Should().StartWith("recepcao/agenda?acao=agendar&paciente=").And.Contain("&profissional=");
        NaFila(t, () => t.Find("[data-acao=convidar]").Click());
        var notificacoes = Services.GetRequiredService<Notificacoes>();
        Esperar(t, () => notificacoes.Itens.Any(n => n.Texto.Contains("Convite enviado", StringComparison.Ordinal)));
        // Convidada, ela desce na lista (quem pede ação vem primeiro) e pode mudar de página; o painel continua com ela.
        Esperar(t, () => t.FindAll("[data-detalhe] [data-ultimo-convite]").Any(c => c.TextContent.Contains("WhatsApp", StringComparison.Ordinal)));
        NaLista(t, "tr[data-paciente]", l => l.TextContent.Contains("Amélia", StringComparison.Ordinal)).GetAttribute("data-estado").Should().Be("Convidado");

        // Sem aceite do convite: a ação principal é ligar e registrar; o aceite fica à mão.
        Escolher(t, "Fábio Guimarães Rocha");
        t.FindAll(".detalhe__pe .botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Registrar contato");
        t.FindAll("[data-sem-aceite]").Should().ContainSingle();
        t.FindAll("[data-acao=aceite]").Should().ContainSingle();
    }

    [Fact]
    public void O_lote_mostra_quantos_e_o_custo_e_so_envia_depois_do_conferi()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=lote]").Click());
        Esperar(t, () => t.FindAll("[data-previa-do-lote]").Count == 1);
        var vao = int.Parse(t.Find("[data-vao]").TextContent, System.Globalization.CultureInfo.InvariantCulture);
        vao.Should().BeGreaterThan(0);
        t.Find("[data-custo]").TextContent.Should().Contain("R$");
        t.Find("[data-texto-do-convite]").TextContent.Should().Contain("Quero agendar").And.NotContain("Lívia", "o convite não leva profissional");
        t.Find("[data-acao=enviar-lote]").HasAttribute("disabled").Should().BeTrue("só depois de conferir");
        NaFila(t, () => t.Find("[data-conferi]").Change(true));
        NaFila(t, () => t.Find("[data-acao=enviar-lote]").Click());
        Esperar(t, () => t.FindAll("[data-resultado-do-lote]").Count == 1);
        t.Find("[data-resultado-do-lote]").TextContent.Should().Contain($"{vao} enviados");
    }

    [Fact]
    public void Regra_sem_nome_mostra_o_erro_junto_do_campo()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-menu-da-linha=configurar-retencao]").Click());
        NaFila(t, () => t.Find("[data-item-do-menu=regras]").Click());
        Esperar(t, () => t.FindAll("[data-regras] li").Count >= 4);
        NaFila(t, () => t.Find("[data-acao=nova-regra]").Click());
        Esperar(t, () => t.FindAll("[data-formulario-da-regra]").Count == 1);
        t.Find("#rr-dias").GetAttribute("value").Should().Be("365", "o sistema preenche o que sabe");
        NaFila(t, () => t.Find("[data-acao=salvar-regra]").Click());
        Esperar(t, () => t.Markup.Contains("Dê um nome à regra", StringComparison.Ordinal));
        t.Find("#rr-nome").GetAttribute("aria-invalid").Should().Be("true");
    }

    [Fact]
    public async Task Com_o_envio_desligado_a_tela_diz_isso_e_ninguem_e_convidado_pelo_whatsapp()
    {
        (await Services.GetRequiredService<IRetencaoNaTela>().SalvarEnvioAsync(false, 0.35m)).Ok.Should().BeTrue();
        var t = Abrir();
        t.Find("[data-envio-desligado]").TextContent.Should().Contain("Nenhum convite sai").And.Contain("estão desligados").And.Contain("direção");
        Escolher(t, "Amélia Torres Vianna");
        t.FindAll("[data-acao=convidar]").Should().BeEmpty("desligado, a tela não oferece envio");
        t.FindAll(".detalhe__pe .botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Registrar contato");
        NaFila(t, () => t.Find("[data-acao=lote]").Click());
        Esperar(t, () => t.FindAll("[data-lote-desligado]").Count == 1);
        t.FindAll("[data-acao=enviar-lote]").Should().BeEmpty("a lista fica pronta, nada sai");
    }

    [Fact]
    public void A_recepcao_trabalha_a_lista_sem_lote_nem_configuracao()
    {
        Services.AddScoped<IUsuarioAtual, Recepcionista>();
        var t = Abrir();
        t.FindAll("[data-acao=lote]").Should().BeEmpty();
        t.FindAll("[data-menu-da-linha=configurar-retencao]").Should().BeEmpty();
        Escolher(t, "Amélia Torres Vianna");
        t.FindAll("[data-acao=convidar]").Should().ContainSingle("um por vez, a recepção convida");
    }

    [Fact]
    public void O_quero_agendar_chega_aos_pedidos_dos_pacientes_com_a_acao_de_agendar()
    {
        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        nav.NavigateTo("recepcao/pre-atendimento?aba=pedidos");
        var t = RenderComponent<PreAtendimento>();
        Esperar(t, () => t.FindAll("[data-pedido=QuerAgendar]").Count > 0);
        NaFila(t, () => t.FindAll("[data-pedido=QuerAgendar]")[0].ParentElement!.Click());
        Esperar(t, () => t.FindAll("[data-acao=agendar-convite]").Count == 1);
        t.Find("[data-acao=agendar-convite]").GetAttribute("href").Should().StartWith("recepcao/agenda?acao=agendar&paciente=");
        t.Find("[data-convite]").TextContent.Should().Contain("Sem voltar há 1 ano");
    }
}
