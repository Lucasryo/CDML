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
/// Recepção › Pacientes para voltar (antiga Retenção) sobre a prévia (o motor de verdade sobre dados fictícios; hoje é quinta, 12/11/2026, 10h). As regras são do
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
        t.Find("h1").TextContent.Should().Be("Pacientes para voltar", "dono, 22/11/2026: CRM + Retenção numa tela só");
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
    public void A_linha_diz_com_quem_foi_a_ultima_consulta_e_o_filtro_de_dias_sem_voltar_separa_as_faixas()
    {
        var t = Abrir();
        var primeira = t.FindAll("tr[data-paciente]")[0];
        primeira.TextContent.Should().MatchRegex(@"há \d+ dias · \S", "a linha diz há quanto tempo e com quem foi a última consulta");
        t.FindAll("th").Select(h => h.TextContent).Should().Contain(["Última consulta", "O que já foi feito"]);
        var naRegra = TotalDaLista(t, "tr[data-paciente]");
        // "Há quanto tempo" (nome diferente da regra) e as faixas a partir do X da regra aberta (1 ano), nunca "até 6 meses".
        t.Find("#filtro-rt-tempo").TextContent.Should().Contain("Há quanto tempo");
        NaFila(t, () => t.Find("#filtro-rt-tempo").Click());
        t.FindAll("[id^=filtro-rt-tempo-op-]").Select(o => o.TextContent.Trim()).Should().Equal("1 ano a 1,5 ano", "1,5 ano a 2 anos", "mais de 2 anos");
        NaFila(t, () => t.FindAll("[id^=filtro-rt-tempo-op-]").First(o => o.TextContent.Contains("1,5 ano a 2 anos", StringComparison.Ordinal)).Click());
        NaFila(t, () => t.Find("[data-menu-fora]").Click());
        Esperar(t, () => t.Find("[data-contagem]").TextContent.Contains(" de ", StringComparison.Ordinal));
        var dias = t.FindAll("tr[data-paciente]").Select(l => int.Parse(System.Text.RegularExpressions.Regex.Match(l.TextContent, @"há (\d+) dias").Groups[1].Value,
            System.Globalization.CultureInfo.InvariantCulture)).ToList();
        dias.Should().NotBeEmpty("a prévia tem quem está entre 1,5 e 2 anos sem voltar").And.OnlyContain(d => d > 547 && d <= 730);
        TotalDaLista(t, "tr[data-paciente]").Should().BeLessThan(naRegra);
        Services.GetRequiredService<Bunit.TestDoubles.FakeNavigationManager>().Uri.Should().Contain("tempo=AteODobro");
    }

    [Fact]
    public void A_barra_filtra_pelo_whatsapp_conta_do_filtro_volta_a_pagina_1_e_tem_o_vazio_proprio()
    {
        var nav = Services.GetRequiredService<Bunit.TestDoubles.FakeNavigationManager>();
        var t = Abrir();
        t.FindAll("[data-barra-filtros=rt]").Should().ContainSingle();
        var naRegra = TotalDaLista(t, "tr[data-paciente]");
        naRegra.Should().BeGreaterThan(10, "a prévia passa de uma página");
        t.Find("[data-contagem]").TextContent.Should().Be($"{naRegra} pacientes");
        IrParaAPagina(t, 2);

        // A pílula aceita vários: marca e fica aberta; o clique fora fecha.
        NaFila(t, () => t.Find("#filtro-rt-whatsapp").Click());
        NaFila(t, () => t.FindAll("[id^=filtro-rt-whatsapp-op-]").First(o => o.TextContent.Contains("Sem celular", StringComparison.Ordinal)).Click());
        NaFila(t, () => t.Find("[data-menu-fora]").Click());
        Esperar(t, () => t.Find("[data-contagem]").TextContent.Contains(" de ", StringComparison.Ordinal));
        var linhas = t.FindAll("tr[data-paciente]");
        linhas.Should().NotBeEmpty().And.OnlyContain(l => l.GetAttribute("data-canal") == "SemCelular");
        t.Find("[data-contagem]").TextContent.Should().Be($"{TotalDaLista(t, "tr[data-paciente]")} de {naRegra} pacientes");
        if (t.FindAll(".paginacao [aria-current=page]").Count == 1) t.Find(".paginacao [aria-current=page]").TextContent.Should().Be("1", "filtrar volta à página 1");
        nav.Uri.Should().Contain("whatsapp=SemCelular").And.NotContain("pagina=");
        t.Find("[data-numero=para-convidar] [data-conta]").TextContent.Should().NotBe("0", "o número do topo é da regra inteira, não do filtro");

        NaFila(t, () => t.Find("#rt-busca").Input("Nome Que Nao Existe"));
        Esperar(t, () => t.FindAll("[data-vazio-do-filtro]").Count == 1);
        t.Find("[data-vazio-do-filtro]").TextContent.Should().Contain($"Há {naRegra} pacientes nesta regra");
        NaFila(t, () => t.Find("[data-acao=limpar-filtros-vazio]").Click());
        Esperar(t, () => t.FindAll("[data-vazio-do-filtro]").Count == 0 && t.Find("[data-contagem]").TextContent == $"{naRegra} pacientes");
    }

    [Fact]
    public void Trocar_de_regra_volta_a_pagina_1_e_vai_para_o_endereco()
    {
        var nav = Services.GetRequiredService<Bunit.TestDoubles.FakeNavigationManager>();
        var t = Abrir();
        IrParaAPagina(t, 2);
        EscolherNoChip(t, "rt-regra", "Eletrocardiograma anual");
        Esperar(t, () => t.Find("[data-resumo-da-regra]").TextContent.Contains("Sem eletrocardiograma", StringComparison.Ordinal));
        if (t.FindAll(".paginacao [aria-current=page]").Count == 1) t.Find(".paginacao [aria-current=page]").TextContent.Should().Be("1");
        nav.Uri.Should().Contain("regra=").And.NotContain("pagina=");
    }

    [Fact]
    public void Convidar_um_paciente_e_a_acao_principal_e_ele_passa_a_convidado()
    {
        var t = Abrir();
        Escolher(t, "Amélia Torres Vianna");
        t.FindAll(".flutua__pe .botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Convidar pelo WhatsApp");
        t.Find("[data-acao=agendar]").GetAttribute("href").Should().StartWith("recepcao/agenda?acao=agendar&paciente=").And.Contain("&profissional=");
        var dialogos = Services.GetRequiredService<Dialogos>();
        NaFila(t, () => t.Find("[data-acao=convidar]").Click());
        Esperar(t, () => dialogos.Atual is not null);
        dialogos.Atual!.Titulo.Should().Be("Mandar o convite para Amélia Torres Vianna pelo WhatsApp?", "a mensagem sai na hora: pergunta antes");
        NaFila(t, () => dialogos.Responder(true));
        var notificacoes = Services.GetRequiredService<Notificacoes>();
        Esperar(t, () => notificacoes.Itens.Any(n => n.Texto.Contains("Convite enviado", StringComparison.Ordinal)));
        // Convidada, ela desce na lista (quem pede ação vem primeiro) e pode mudar de página; o painel continua com ela.
        Esperar(t, () => t.FindAll("[data-detalhe] [data-ultimo-convite]").Any(c => c.TextContent.Contains("WhatsApp", StringComparison.Ordinal)));
        NaLista(t, "tr[data-paciente]", l => l.TextContent.Contains("Amélia", StringComparison.Ordinal)).GetAttribute("data-estado").Should().Be("Convidado");

        // Sem aceite do convite: a ação principal é ligar e registrar; o aceite fica à mão.
        Escolher(t, "Fábio Guimarães Rocha");
        t.FindAll(".flutua__pe .botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Registrar contato");
        t.FindAll("[data-sem-aceite]").Should().ContainSingle();
        t.FindAll("[data-acao=aceite]").Should().BeEmpty("o aceite mora no menu Mais ações, o rodapé fica numa altura só");
        NaFila(t, () => t.Find("[data-detalhe] [data-menu-da-linha^=mais-], .flutua__pe [data-menu-da-linha^=mais-]").Click());
        t.FindAll("[data-item-do-menu=aceite]").Should().ContainSingle();
        t.FindAll("[data-item-do-menu=nao-receber]").Should().ContainSingle();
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
        t.FindAll(".flutua__pe .botao--principal").Should().ContainSingle().Which.TextContent.Should().Contain("Registrar contato");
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
}
