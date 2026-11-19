using Bunit;
using CDML.Web.Previa;
using CDML.Web.Telas.Faturamento;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// A aba Lotes de Auditoria e lotes sobre a prévia (hoje: 12/11/2026): o lote 1 do Convênio Fictício A (guia 146) entregue em
/// 19/10, o lote 1 da Operadora Exemplo (guia 152) gerado em 06/11 e aguardando, e as guias 147, 149 e 150 baixadas sem lote.
/// </summary>
public class LotesTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Auditoria> Abrir()
    {
        var t = RenderComponent<Auditoria>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0 && t.FindAll(".segmentado--abas [role=tab]").Count == 2
                         && t.FindAll(".segmentado--abas [role=tab]")[1].TextContent.Contains('2', StringComparison.Ordinal));
        NaFila(t, () => t.Find("#aba-lotes").Click());
        Esperar(t, () => t.FindAll("tr[data-lote]").Count > 0);
        return t;
    }

    [Fact]
    public void Lotes_mostram_os_numeros_as_baixadas_sem_lote_e_a_situacao_sem_nunca_dizer_enviado()
    {
        var t = Abrir();
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Baixadas sem lote", "Lotes gerados no mês", "Entregues no mês", "Aguardando entrega");
        t.FindAll("[data-numero] [data-conta]").Select(n => n.TextContent).Should().Equal("3", "1", "0", "1");
        t.Find("[data-acao=gerar-lotes]").TextContent.Should().Contain("Gerar lotes das 3 baixadas");
        t.Find("[data-acao=gerar-lotes]").ClassList.Should().Contain("botao--principal");
        t.FindAll("[data-sem-lote] tbody tr").Should().HaveCount(3);
        t.FindAll("[data-impedimento]").Should().BeEmpty("a prévia tem CNES e CNPJ fictícios");

        var linhas = t.FindAll("tr[data-lote]");
        linhas.Select(l => l.QuerySelector("[data-situacao]")!.TextContent).Should().Equal("Gerado · aguardando entrega", "Entregue em 19/10 · PRT-2026-000184");
        linhas[0].TextContent.Should().Contain("Operadora Exemplo");
        t.Markup.Should().NotContainEquivalentOf("enviado");
    }

    [Fact]
    public void Lote_escolhido_mostra_as_guias_baixa_o_arquivo_e_cancelar_pede_o_motivo_e_libera_as_guias()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("tr[data-lote-situacao=gerado]").Click());
        Esperar(t, () => t.FindAll("[data-guias-do-lote] a").Count == 1);
        t.Find("[data-guias-do-lote] a").GetAttribute("data-guia-numero").Should().Be("152");
        t.Find("[data-frase-da-situacao]").TextContent.Should().Contain("ainda não foi entregue");
        t.FindAll("[data-acao=baixar-xml]").Should().ContainSingle();
        t.FindAll("[data-acao=registrar-entrega]").Should().ContainSingle();

        NaFila(t, () => t.Find("[data-acao=cancelar-lote]").Click());
        Esperar(t, () => t.FindAll("#lote-motivo").Count == 1);
        NaFila(t, () => t.Find("[data-acao=confirmar-cancelamento]").Click());
        Esperar(t, () => t.FindAll("#lote-motivo-erro").Count == 1);
        t.Find("#lote-motivo-erro").TextContent.Should().Contain("Diga o motivo do cancelamento");

        t.Find("#lote-motivo").Input("Carteirinha errada numa das guias");
        NaFila(t, () => t.Find("[data-acao=confirmar-cancelamento]").Click());
        Esperar(t, () => t.FindAll("#lote-motivo").Count == 0 && t.FindAll("tr[data-lote-situacao=cancelado]").Count == 1);
        t.Find("[data-numero=sem-lote] [data-conta]").TextContent.Should().Be("4", "a guia do lote cancelado volta para as baixadas sem lote");
    }

    [Fact]
    public void Registrar_entrega_pede_o_protocolo_e_gerar_um_grupo_cria_o_lote_aguardando()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("tr[data-lote-situacao=gerado]").Click());
        Esperar(t, () => t.FindAll("[data-acao=registrar-entrega]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=registrar-entrega]").Click());
        Esperar(t, () => t.FindAll("#lote-entrega-protocolo").Count == 1);
        NaFila(t, () => t.Find("[data-acao=confirmar-entrega]").Click());
        Esperar(t, () => t.FindAll("#lote-entrega-protocolo-erro").Count == 1);
        t.Find("#lote-entrega-protocolo").Input("PRT-9");
        NaFila(t, () => t.Find("[data-acao=confirmar-entrega]").Click());
        Esperar(t, () => t.FindAll("tr[data-lote-situacao=gerado]").Count == 0);
        t.FindAll("[data-situacao]").Select(s => s.TextContent).Should().Contain("Entregue em 12/11 · PRT-9");

        NaFila(t, () => t.FindAll("[data-acao=gerar-um]")[0].Click());
        ResponderSim(t);
        Esperar(t, () => t.FindAll("tr[data-lote]").Count == 3);
        t.Find("[data-numero=sem-lote] [data-conta]").TextContent.Should().Be("2");
        t.FindAll("tr[data-lote-situacao=gerado]").Should().ContainSingle();
    }

    [Fact]
    public void Sem_CNES_a_geracao_fica_bloqueada_com_a_frase_e_a_porta_para_os_dados_da_clinica()
    {
        var banco = Services.GetRequiredService<BancoDaPrevia>();
        banco.Clinica = banco.Clinica with { Cnes = null };
        var t = Abrir();
        t.Find("[data-impedimento]").TextContent.Should().Contain("Gerar lote está bloqueado").And.Contain("Falta o CNES da clínica");
        t.Find("[data-acao=abrir-dados-da-clinica]").GetAttribute("href").Should().Be("configuracao/integracoes?aba=clinica");
        t.Find("[data-acao=gerar-lotes]").HasAttribute("disabled").Should().BeTrue();
        t.FindAll("[data-acao=gerar-um]").Should().BeEmpty();
    }
}
