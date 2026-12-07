using Bunit;
using CDML.Web.Telas.Consultorio.Modelos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Achados do Bot Consultório na produção de teste (19/11, dados fictícios), reproduzidos sobre a prévia: nada de botão mudo
/// (lição 2) e nada de ação ignorada em silêncio.
/// </summary>
public class AchadosDoBotConsultorioTests : ContextoDasTelas
{
    [Fact]
    public void A_faixa_da_minha_agenda_nao_tem_mais_pedir_retorno()
    {
        // 07/12/2026 (dono): o pedido de retorno saiu do sistema; a faixa fica só com os recados e os documentos pedidos.
        var t = RenderComponent<PendenciasNaMinhaAgenda>();
        Esperar(t, () => t.FindAll("[data-pendencias-da-agenda]").Count == 1);
        Esperar(t, () => t.FindAll("[data-recados-para-mim]").Count == 1);
        t.FindAll("[data-acao=pedir-retorno]").Should().BeEmpty();
        t.Markup.Should().NotContain("Pedir retorno");
    }

    [Fact]
    public void Cid_repetido_nos_favoritos_diz_que_ja_esta_la()
    {
        VerComoProfissional();
        var t = RenderComponent<MeusModelos>();
        Esperar(t, () => t.FindAll("#aba-cids").Count == 1);
        NaFila(t, () => t.Find("#aba-cids").Click());
        Esperar(t, () => t.FindAll("[data-form-cid]").Count == 1);

        NaFila(t, () => t.Find("#mc-cid").Input("J02.9"));
        NaFila(t, () => t.Find("[data-form-cid]").Submit());
        Esperar(t, () => t.FindAll("[data-cid='J02.9']").Count == 1);

        NaFila(t, () => t.Find("#mc-cid").Input("j02.9"));
        NaFila(t, () => t.Find("[data-form-cid]").Submit());
        Esperar(t, () => t.FindAll("#mc-cid-erro").Count == 1);
        t.Find("#mc-cid-erro").TextContent.Should().Contain("J02.9 já está nos favoritos.");
        t.FindAll("[data-cid='J02.9']").Should().ContainSingle("não duplica");
    }
}
