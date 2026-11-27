using AngleSharp.Dom;
using Bunit;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;

namespace CDML.Testes.Telas;

/// <summary>
/// Regra do dono: nunca pop-out dentro de pop-out; a ação abre NO LUGAR, com "Voltar". Em cada tela da recepção, a ação do detalhe
/// grande que abria um 2º pop-out por cima agora troca o conteúdo do mesmo pop-out (VistaNoLugar): um só .sobreposto na tela, e o
/// "Voltar" devolve o detalhe, ainda aberto.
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

    private void Provar<T>(string? aba, params string[] acoes) where T : IComponent
    {
        var t = RenderComponent<T>();
        if (aba is not null)
        {
            Passo(t, "aba", () => t.FindAll($"#aba-{aba}").Count == 1);
            NaFila(t, () => t.Find($"#aba-{aba}").Click());
        }
        Passo(t, "linhas", () => t.FindAll("tr[data-linha]").Count > 0);

        // A 1ª linha que tem a ação no detalhe (nem toda linha tem: o horário já atendido não cancela).
        IElement? acao = null;
        var total = t.FindAll("tr[data-linha]").Count;
        for (var i = 0; i < total && acao is null; i++)
        {
            var k = i;
            NaFila(t, () => t.FindAll("tr[data-linha]")[k].Click());
            Passo(t, "detalhe aberto", () => t.FindAll(".sobreposto").Count == 1);
            acao = acoes.Select(a => t.FindAll($".sobreposto [data-acao={a}]") is { Count: > 0 } bs ? bs[0] : null).FirstOrDefault(b => b is not null);
            if (acao is null)
            {
                NaFila(t, () => t.Find(".sobreposto .flutua__fechar button").Click());
                Passo(t, "detalhe fechado", () => t.FindAll(".sobreposto").Count == 0);
            }
        }
        acao.Should().NotBeNull($"alguma linha de {typeof(T).Name} tem uma destas ações no detalhe: {string.Join(", ", acoes)}");
        var qual = acao!.GetAttribute("data-acao");
        NaFila(t, () => acao.Click());

        Passo(t, "vista no lugar", () => t.FindAll(".sobreposto [data-no-lugar]").Count == 1);
        t.FindAll(".sobreposto").Should().ContainSingle($"\"{qual}\" em {typeof(T).Name} abre no lugar, não num 2º pop-out");

        NaFila(t, () => t.Find(".sobreposto [data-acao=voltar-no-lugar]").Click());
        Passo(t, "voltou", () => t.FindAll("[data-no-lugar]").Count == 0);
        t.FindAll(".sobreposto").Should().ContainSingle("o Voltar devolve o detalhe, que continua aberto");
    }

    [Fact]
    public void Recepcao_do_dia_cancelar_prioridade_e_receber_abrem_no_lugar() =>
        Provar<RecepcaoDoDia>(null, "cancelar", "prioridade", "receber");

    [Fact]
    public void Pacientes_carteirinha_e_contato_abrem_no_lugar_da_ficha()
    {
        Provar<Pacientes>(null, "incluir-carteirinha");
        Provar<Pacientes>(null, "registrar-contato");
    }

    [Fact]
    public void Recados_o_passo_abre_no_lugar() => Provar<RecadosEPendencias>(null, "resolver", "responder", "ligar-de-volta");

    [Fact]
    public void Documentos_o_passo_abre_no_lugar() => Provar<RecadosEPendencias>("documentos", "avisar", "entregar", "cancelar-documento");

    [Fact]
    public void Retornos_o_passo_abre_no_lugar() => Provar<RecadosEPendencias>("retornos", "registrar-contato", "dispensar");

    [Fact]
    public void Pedidos_do_portal_recusar_abre_no_lugar() => Provar<PedidosDoPortal>(null, "recusar");

    [Fact]
    public void Entradas_e_saidas_estornar_abre_no_lugar() => Provar<EntradasESaidas>(null, "estornar");
}
