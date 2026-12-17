using AngleSharp.Dom;
using Bunit;
using CDML.Web.Telas.Faturamento;
using CDML.Web.Telas.Financeiro;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;

namespace CDML.Testes.Telas;

/// <summary>
/// Regra do dono: nunca pop-out dentro de pop-out; a ação abre NO LUGAR, com "Voltar". Em cada tela da recepção, a ação do detalhe
/// grande que abria um 2º pop-out por cima agora troca o conteúdo do mesmo pop-out (VistaNoLugar): um só .sobreposto na tela, e o
/// "Voltar" devolve o detalhe, ainda aberto. A exceção é a AÇÃO SEM VOLTA (botão de perigo: estornar, cancelar, dar como perda,
/// recusar): ela fica no diálogo de confirmação por cima, porque ação sem volta nunca fica em pop-out de ação (regra do dono).
/// </summary>
public class SemPopOutSobrePopOutTests : ContextoDasTelas
{
    private static void Passo(IRenderedFragment t, string passo, Func<bool> ok)
    {
        try { Esperar(t, ok); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var acoes = string.Join(", ", t.FindAll(".sobreposto [data-acao]").Select(b => b.GetAttribute("data-acao")));
            throw new InvalidOperationException($"Parou em \"{passo}\": {t.FindAll(".sobreposto").Count} pop-out(s); linhas {t.FindAll("tr[data-linha]").Count}; ações: [{acoes}]", ex);
        }
    }

    private void Provar<T>(string? aba, params string[] acoes) where T : IComponent => ProvarNa<T>(aba, "tr[data-linha]", acoes);

    private void ProvarNa<T>(string? aba, string linha, params string[] acoes) where T : IComponent
    {
        var t = RenderComponent<T>();
        if (aba is not null)
        {
            Passo(t, "aba", () => t.FindAll($"#aba-{aba}").Count == 1);
            NaFila(t, () => t.Find($"#aba-{aba}").Click());
        }
        Passo(t, "linhas", () => t.FindAll(linha).Count > 0);

        // A 1ª linha que tem a ação no detalhe (nem toda linha tem: o horário já atendido não cancela).
        IElement? acao = null;
        var total = t.FindAll(linha).Count;
        for (var i = 0; i < total && acao is null; i++)
        {
            var k = i;
            NaFila(t, () => t.FindAll(linha)[k].Click());
            Passo(t, "detalhe aberto", () => t.FindAll(".sobreposto").Count == 1);
            IElement? Achar() => acoes.Select(a => t.FindAll($".sobreposto [data-acao={a}]") is { Count: > 0 } bs ? bs[0] : null).FirstOrDefault(b => b is not null);
            // O detalhe pode ler o dado depois de abrir (o repasse do profissional): espera o estado, não o tempo.
            try { t.WaitForState(() => Achar() is not null || t.FindAll(".sobreposto [data-estado=carregando], .sobreposto .esqueleto").Count == 0 && t.FindAll(".sobreposto [data-acao]").Count > 0, TimeSpan.FromSeconds(3)); }
            catch (Bunit.Extensions.WaitForHelpers.WaitForFailedException) { /* esta linha não tem a ação: tenta a próxima */ }
            acao = Achar();
            if (acao is null)
            {
                NaFila(t, () => t.Find(".sobreposto .flutua__fechar button").Click());
                Passo(t, "detalhe fechado", () => t.FindAll(".sobreposto").Count == 0);
            }
        }
        Principais(t).Should().BeLessThanOrEqualTo(1, "uma ação principal só no detalhe (LICOES 25)");
        acao.Should().NotBeNull($"alguma linha de {typeof(T).Name} tem uma destas ações no detalhe: {string.Join(", ", acoes)}");
        var qual = acao!.GetAttribute("data-acao");
        NaFila(t, () => acao.Click());

        Passo(t, "vista no lugar", () => t.FindAll(".sobreposto [data-no-lugar]").Count == 1);
        t.FindAll(".sobreposto").Should().ContainSingle($"\"{qual}\" em {typeof(T).Name} abre no lugar, não num 2º pop-out");
        Principais(t).Should().BeLessThanOrEqualTo(1, $"uma ação principal só na vista no lugar de \"{qual}\" (LICOES 25)");

        NaFila(t, () => t.Find(".sobreposto [data-acao=voltar-no-lugar]").Click());
        Passo(t, "voltou", () => t.FindAll("[data-no-lugar]").Count == 0);
        t.FindAll(".sobreposto").Should().ContainSingle("o Voltar devolve o detalhe, que continua aberto");
    }

    private void SemVoltaPorCima<T>(string? aba, string linha, params string[] acoes) where T : IComponent
    {
        var t = RenderComponent<T>();
        if (aba is not null) { Passo(t, "aba", () => t.FindAll($"#aba-{aba}").Count == 1); NaFila(t, () => t.Find($"#aba-{aba}").Click()); }
        Passo(t, "linhas", () => t.FindAll(linha).Count > 0);
        IElement? acao = null;
        var total = t.FindAll(linha).Count;
        for (var i = 0; i < total && acao is null; i++)
        {
            var k = i;
            NaFila(t, () => t.FindAll(linha)[k].Click());
            Passo(t, "detalhe aberto", () => t.FindAll(".sobreposto").Count == 1);
            IElement? Achar() => acoes.Select(a => t.FindAll($".sobreposto [data-acao={a}]") is { Count: > 0 } bs ? bs[0] : null).FirstOrDefault(b => b is not null);
            try { t.WaitForState(() => Achar() is not null, TimeSpan.FromSeconds(2)); }
            catch (Bunit.Extensions.WaitForHelpers.WaitForFailedException) { /* esta linha não tem a ação */ }
            acao = Achar();
            if (acao is null) { NaFila(t, () => t.Find(".sobreposto .flutua__fechar button").Click()); Passo(t, "detalhe fechado", () => t.FindAll(".sobreposto").Count == 0); }
        }
        acao.Should().NotBeNull($"alguma linha de {typeof(T).Name} tem: {string.Join(", ", acoes)}");
        NaFila(t, () => acao!.Click());
        Passo(t, "confirmação", () => t.FindAll(".sobreposto [role=alertdialog]").Count == 1);
        t.FindAll("[data-no-lugar]").Should().BeEmpty($"{typeof(T).Name}: ação sem volta não vai para dentro do pop-out de ação");
        t.Find(".sobreposto [role=alertdialog]").ClassList.Should().Contain("modal--dialogo");
    }

    /// <summary>Botões principais (cheios) e perigosos de confirmação dentro do pop-out aberto.</summary>
    private static int Principais(IRenderedFragment t) => t.FindAll(".sobreposto .botao--principal").Count;

    [Fact]
    public void Recepcao_do_dia_prioridade_e_receber_abrem_no_lugar() =>
        Provar<RecepcaoDoDia>(null, "prioridade", "receber");

    [Fact]
    public void Pacientes_carteirinha_e_contato_abrem_no_lugar_da_ficha()
    {
        Provar<Pacientes>(null, "incluir-carteirinha");
        Provar<Pacientes>(null, "registrar-contato");
    }

    [Fact]
    public void Recados_o_passo_abre_no_lugar() => Provar<RecadosEPendencias>(null, "resolver", "responder", "ligar-de-volta");

    [Fact]
    public void Documentos_o_passo_abre_no_lugar() => Provar<RecadosEPendencias>("documentos", "avisar", "entregar");

    [Fact]
    public void Retornos_o_passo_abre_no_lugar() => Provar<RecadosEPendencias>("retornos", "registrar-contato");

    [Fact]
    public void Pedidos_do_portal_propor_abre_no_lugar() => Provar<PedidosDoPortal>(null, "propor");

    [Fact]
    public void Sem_volta_confirma_por_cima_em_dialogo_nunca_no_pop_out_de_acao()
    {
        SemVoltaPorCima<EntradasESaidas>(null, "tr[data-linha]", "estornar");
        SemVoltaPorCima<RecepcaoDoDia>(null, "tr[data-linha]", "cancelar");
        SemVoltaPorCima<ContasAPagar>(null, "tr[data-linha]", "estornar-pagamento", "cancelar-conta");
        SemVoltaPorCima<Estoque>(null, "tr[data-linha-item]", "estornar-movimento");
    }

    [Fact]
    public void Glosas_o_passo_do_recurso_abre_no_lugar() => Provar<Glosas>(null, "preparar", "reescrever", "envio", "resposta");

    [Fact]
    public void Contas_a_receber_o_recibo_abre_no_lugar() => Provar<ContasAReceber>(null, "recibo");

    [Fact]
    public void Repasses_demonstrativo_e_ajuste_abrem_no_lugar()
    {
        Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>(Services).NavigateTo("repasses?visao=mes");   // o demonstrativo e o ajuste são do Mês
        ProvarNa<Repasses>(null, "tr[data-linha-profissional]", "abrir-demonstrativo", "incluir-ajuste");
    }

    [Fact]
    public void Auditoria_registrar_entrega_abre_no_lugar() => Provar<Auditoria>("lotes", "registrar-entrega");

    [Fact]
    public void Guias_resolver_troca_o_detalhe_pela_guia_e_volta_ao_fechar()
    {
        var t = RenderComponent<Guias>();
        Passo(t, "guias", () => t.FindAll("li[data-guia]").Count > 0 && t.FindAll("[data-com-pendencia]").Count == 1);
        NaLista(t, "li[data-guia]", l => l.GetAttribute("data-guia-numero") == "160");
        NaFila(t, () => t.Find("li[data-guia][data-guia-numero='160'] .titulo__nome").Click());
        Passo(t, "resolver", () => t.FindAll("[data-detalhe] [data-acao-trilha=resolver]").Count == 1);
        NaFila(t, () => t.Find("[data-detalhe] [data-acao-trilha=resolver]").Click());

        Passo(t, "a guia aberta", () => t.FindAll("[data-flutuante=ng]").Count == 1);
        t.FindAll(".sobreposto").Should().ContainSingle("a guia toma o lugar do detalhe, não abre por cima dele");
        t.FindAll("[data-flutuante=detalhe-da-guia]").Should().BeEmpty();

        NaFila(t, () => t.Find("[data-flutuante=ng] [data-acao=cancelar]").Click());
        Passo(t, "o detalhe de volta", () => t.FindAll("[data-flutuante=detalhe-da-guia]").Count == 1);
        t.FindAll(".sobreposto").Should().ContainSingle();
    }
}
