using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Financeiro.ValoresDoRepasse;

namespace CDML.Testes.Telas;

/// <summary>
/// v121 (dono, 17/12/2026): Repasses › Valores do repasse, sobre a prévia (a mesma montagem do serviço real, regras inventadas: 50%
/// no particular e 60% no Convênio Fictício A para todos; o primeiro profissional tem R$ 80,00 por consulta). O profissional se
/// escolhe na lista ao lado, sem pop-out; a célula vazia mostra em cinza a regra que vale; o valor muda na própria célula.
/// </summary>
public class ValoresDoRepasseTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Tela> Abrir()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-valores-do-repasse][data-lido=sim]").Count == 1);
        return t;
    }

    private static AngleSharp.Dom.IElement Celula(IRenderedFragment t, string linha, string coluna) =>
        t.FindAll("tr[data-linha]").Single(l => l.QuerySelector("[data-atendimento]")!.GetAttribute("data-atendimento") == linha)
            .QuerySelector($"td[data-celula='{coluna}']")!;

    private static string Texto(AngleSharp.Dom.IElement e) => System.Text.RegularExpressions.Regex.Replace(e.TextContent.Replace(' ', ' '), @"\s+", " ").Trim();

    [Fact]
    public void Abre_no_primeiro_profissional_com_a_regra_geral_no_topo_e_o_cinza_do_que_vale()
    {
        var t = Abrir();
        t.FindAll("[data-flutuante]").Should().BeEmpty("o profissional se escolhe na lista ao lado, sem pop-out");
        t.FindAll(".pessoa-do-repasse[aria-current=true]").Should().ContainSingle();
        t.FindAll("tr[data-linha]")[0].GetAttribute("data-linha").Should().Be("geral");
        t.FindAll("th[data-coluna-th]").Select(th => th.TextContent.Trim()).Should().StartWith(["Particular"]).And.Contain("Convênio Fictício A");

        Celula(t, "Consulta clínica", "particular").GetAttribute("data-propria").Should().Be("sim");
        Texto(Celula(t, "Consulta clínica", "particular")).Should().Contain("80,00").And.Contain("por atendimento");
        var retorno = Celula(t, "Retorno", "particular");
        retorno.GetAttribute("data-propria").Should().BeNull();
        Texto(retorno).Should().Contain("50%").And.Contain("regra geral");
        t.Find("#vr-vale-desde").GetAttribute("value").Should().Be("01/11/2026", "o \"Vale desde\" já vem no 1º dia do mês aberto");
        t.Markup.Should().NotContain("@if").And.NotContain("{{");
    }

    [Fact]
    public void Pacote_e_guia_sem_codigo_so_leem_e_a_aba_filtra()
    {
        var t = Abrir();
        var pacote = Celula(t, "Pacote de 10 sessões", "particular");
        pacote.QuerySelectorAll("[data-herdado]").Should().ContainSingle("o pacote segue a sessão: não se edita aqui");
        pacote.QuerySelector("[data-herdado]")!.GetAttribute("title").Should().Contain("Sessão de psicoterapia");

        NaFila(t, () => t.FindAll("[role=tab]").Single(a => a.TextContent.Contains("Exames", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("tr[data-linha]").All(l => l.GetAttribute("data-linha") == "geral" || l.TextContent.Contains("Ultrassom", StringComparison.Ordinal)
            || l.GetAttribute("data-linha") == "natureza:Exame"));
        // v122 (A12): a natureza Exame tem linha própria, como em Equipe › Nova regra.
        t.FindAll("[data-atendimento]").Select(a => a.GetAttribute("data-atendimento")).Should().Equal(["Todos os atendimentos", "Exame", "Ultrassom Exemplo"],
            "a regra geral fica em toda aba, junto dos exames");
    }

    [Fact]
    public void Muda_o_valor_na_celula_e_recusa_o_que_nao_e_valor_junto_dela()
    {
        var t = Abrir();
        NaFila(t, () => Celula(t, "Retorno", "particular").QuerySelector("[data-acao=editar-repasse]")!.Click());
        Esperar(t, () => t.FindAll("#vr-celula").Count == 1);

        NaFila(t, () => t.Find("#vr-celula").Change("abc"));
        NaFila(t, () => t.Find("[data-acao=salvar-repasse]").Click());
        Esperar(t, () => t.FindAll("[data-erro-da-celula]").Count == 1);
        t.Find("[data-erro-da-celula]").TextContent.Should().Contain("reais").And.Contain("percentual");
        t.FindAll("#vr-celula").Should().HaveCount(1, "a célula segue aberta com o erro");

        NaFila(t, () => t.Find("#vr-celula").Change("70"));
        NaFila(t, () => t.Find("[data-acao=salvar-repasse]").Click());
        Esperar(t, () => Celula(t, "Retorno", "particular").GetAttribute("data-propria") == "sim");
        Texto(Celula(t, "Retorno", "particular")).Should().Contain("70,00");
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto.StartsWith("Valor salvo.", StringComparison.Ordinal));
    }

    [Fact]
    public void Vale_desde_futuro_volta_junto_da_data_e_a_celula_nao_muda()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("#vr-vale-desde").Change("20/11/2026"));
        NaFila(t, () => Celula(t, "Retorno", "particular").QuerySelector("[data-acao=editar-repasse]")!.Click());
        Esperar(t, () => t.FindAll("#vr-celula").Count == 1);
        NaFila(t, () => t.Find("#vr-celula").Change("70"));
        NaFila(t, () => t.Find("[data-acao=salvar-repasse]").Click());

        Esperar(t, () => t.Find("#vr-vale-desde").GetAttribute("aria-invalid") == "true");
        t.Markup.Should().Contain("Configuração › Equipe");
        t.FindAll("[data-erro-da-celula]").Should().BeEmpty("o erro é da data, não do valor");
        Celula(t, "Retorno", "particular").GetAttribute("data-propria").Should().BeNull();

        // Prova negativa: com a data de hoje, o mesmo valor grava.
        NaFila(t, () => t.Find("#vr-vale-desde").Change("12/11/2026"));
        NaFila(t, () => t.Find("[data-acao=salvar-repasse]").Click());
        Esperar(t, () => Celula(t, "Retorno", "particular").GetAttribute("data-propria") == "sim");
        t.Find("#vr-vale-desde").GetAttribute("aria-invalid").Should().BeNull();
    }

    [Fact]
    public void Trocar_de_profissional_le_a_tabela_dele()
    {
        var t = Abrir();
        var outros = t.FindAll(".pessoa-do-repasse:not([aria-current])");
        outros.Should().NotBeEmpty();
        var nome = outros[0].GetAttribute("data-profissional");

        NaFila(t, () => t.FindAll(".pessoa-do-repasse:not([aria-current])")[0].Click());
        Esperar(t, () => t.FindAll($".pessoa-do-repasse[aria-current=true][data-profissional='{nome}']").Count == 1
            && t.FindAll("[data-valores-do-repasse][data-lido=sim]").Count == 1);
        Celula(t, "Consulta clínica", "particular").GetAttribute("data-propria").Should().BeNull("só o primeiro tem valor próprio na consulta");
        Texto(Celula(t, "Consulta clínica", "particular")).Should().Contain("50%");
    }

    [Fact]
    public void No_celular_o_campo_de_escolha_mostra_o_escolhido_e_troca_de_profissional()
    {
        // v122 (dono, 17/12, iPhone): abaixo de 1024 a lista ao lado some (CSS) e o campo de escolha com busca leva ao mesmo lugar.
        var t = Abrir();
        var ativa = t.Find(".pessoa-do-repasse[aria-current=true]").GetAttribute("data-profissional");
        t.Find("#vr-profissional").TextContent.Should().Contain(ativa);
        var nome = t.FindAll(".pessoa-do-repasse:not([aria-current])")[0].GetAttribute("data-profissional")!;

        NaFila(t, () => t.Find("#vr-profissional").Click());
        Esperar(t, () => t.FindAll("[data-escolha-busca]").Count == 1);
        NaFila(t, () => t.FindAll("[data-escolha-popout=vr-profissional] [role=option]").Single(o => o.TextContent.Contains(nome, StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll($".pessoa-do-repasse[aria-current=true][data-profissional='{nome}']").Count == 1
            && t.FindAll("[data-valores-do-repasse][data-lido=sim]").Count == 1);
        t.Find("#vr-profissional").TextContent.Should().Contain(nome);
    }

    private sealed class SoLeitura(CDML.Web.Contratos.ITabelaDoRepasseNaTela dentro) : CDML.Web.Contratos.ITabelaDoRepasseNaTela
    {
        public async Task<CDML.Aplicacao.Financeiro.TabelaDoRepasse> LerAsync(Guid? profissionalId, CancellationToken ct = default) =>
            await dentro.LerAsync(profissionalId, ct) with { Pode = false };
        public Task<CDML.Web.Contratos.ResultadoDaAcao> DefinirAsync(CDML.Aplicacao.Financeiro.PedidoDeValorDoRepasse pedido, CancellationToken ct = default) =>
            dentro.DefinirAsync(pedido, ct);
    }

    [Fact]
    public void Quem_nao_configura_repasses_le_por_que_nao_muda()
    {
        // v122 (A10 do teste de Gestão e Financeiro): o perfil Financeiro via todo "Mudar" desligado sem porquê.
        Services.AddSingleton<CDML.Web.Contratos.ITabelaDoRepasseNaTela>(sp => new SoLeitura(ActivatorUtilities.CreateInstance<CDML.Web.Previa.TabelaDoRepasseDaPrevia>(sp)));
        var t = Abrir();
        t.Find("[data-so-o-gestor-muda]").TextContent.Should().Contain("gestor");
        t.FindAll("[data-vale-de-hoje]").Should().BeEmpty("quem não muda não precisa saber de quando vale a mudança");
    }
}
