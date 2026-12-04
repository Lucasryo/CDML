using Bunit;
using CDML.Dominio.Recursos;
using CDML.Testes.Telas;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Configuracao.Recursos;

namespace CDML.Testes.Recursos;

/// <summary>
/// v111 (dono, 03/12/2026: "melhorar o feature flag") na tela Configuração › Recursos, na prévia (dados fictícios): a busca filtra
/// a lista, o detalhe diz de quem o recurso depende e o que desliga junto, a confirmação de desligar avisa o que vai junto, o
/// histórico geral mostra as mudanças com o nome do recurso, e nenhuma chave técnica vira texto da tela.
/// </summary>
public class RecursosV111TelaTests : ContextoDasTelas
{
    private IRenderedComponent<Tela> Abrir()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-recurso]").Count > 0);
        return t;
    }

    [Fact]
    public void A_busca_filtra_a_lista_e_sem_achado_oferece_limpar()
    {
        var t = Abrir();
        t.FindAll("[data-recurso]").Should().HaveCount(CatalogoDeRecursos.Todos.Count);

        NaFila(t, () => t.Find("#rc-busca").Input("boleto"));
        Esperar(t, () => t.FindAll("[data-recurso]").Count == 1);
        t.Find("[data-recurso]").GetAttribute("data-recurso").Should().Be(CatalogoDeRecursos.LeituraDoBoleto);
        t.Find("[data-abas]").TextContent.Should().Contain("Financeiro", "as abas seguem, com a contagem do que a busca achou");

        // Prova negativa: o que não existe não aparece, e a tela dá a saída.
        NaFila(t, () => t.Find("#rc-busca").Input("palavra que nenhum recurso tem"));
        Esperar(t, () => t.FindAll("[data-sem-achados]").Count == 1);
        t.FindAll("[data-recurso]").Should().BeEmpty();
        NaFila(t, () => t.Find("[data-acao=limpar-busca]").Click());
        Esperar(t, () => t.FindAll("[data-recurso]").Count == CatalogoDeRecursos.Todos.Count);
    }

    [Fact]
    public void O_detalhe_diz_de_quem_depende_e_o_que_desliga_junto_e_desligar_avisa()
    {
        var textos = new List<string>();
        var dialogos = Services.GetRequiredService<Dialogos>();
        dialogos.Mudou += () =>
        {
            if (dialogos.Atual is not { } p) return;
            textos.Add(p.Texto);
            dialogos.Responder(false);   // a pessoa lê o aviso e desiste: nada muda
        };
        var t = Abrir();

        NaFila(t, () => t.Find($"[data-interruptor='{CatalogoDeRecursos.PortalDoPaciente}']").Click());
        Esperar(t, () => textos.Count == 1);
        textos[0].Should().Contain("Desliga junto: Marcar pelo portal, Pedido de agendamento pelo portal, PIX no portal", "os três do núcleo continuam na frente")
            .And.Contain($"Desliga junto: {string.Join(", ", CatalogoDeRecursos.DependentesDe(CatalogoDeRecursos.PortalDoPaciente).Select(d => d.Nome))}.", "o aviso lista TODOS os que desligam junto");
        t.Find($"[data-interruptor='{CatalogoDeRecursos.PortalDoPaciente}']").GetAttribute("aria-checked").Should().Be("true", "desistiu: segue ligado");

        NaFila(t, () => t.Find($"[data-recurso='{CatalogoDeRecursos.PortalDoPaciente}']").Click());
        Esperar(t, () => t.FindAll("[data-detalhe-recurso]").Count == 1);
        t.Find("[data-desligam-junto]").TextContent.Should().Contain("Marcar pelo portal").And.Contain("PIX no portal");
        t.FindAll("[data-depende-de]").Should().BeEmpty("o portal não depende de ninguém");
        NaFila(t, () => t.Find("[data-flutuante=recurso] .flutua__fechar button").Click());
        Esperar(t, () => t.FindAll("[data-detalhe-recurso]").Count == 0);

        NaFila(t, () => t.Find($"[data-recurso='{CatalogoDeRecursos.PixNoPortal}']").Click());
        Esperar(t, () => t.FindAll("[data-detalhe-recurso]").Count == 1);
        t.Find("[data-depende-de]").TextContent.Should().Contain("Depende de: Portal do paciente");
        t.FindAll("[data-desligam-junto]").Should().BeEmpty("nada depende do PIX no portal");
    }

    [Fact]
    public void O_historico_geral_mostra_as_mudancas_pelo_nome_e_a_tela_nao_escreve_chave_tecnica()
    {
        ResponderSimATudo();
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=historico]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=historico-dos-recursos] [data-estado=vazio]").Count == 1);
        t.Find("[data-flutuante=historico-dos-recursos]").TextContent.Should().Contain("Nenhuma mudança ainda");
        NaFila(t, () => t.Find("[data-flutuante=historico-dos-recursos] .flutua__fechar button").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=historico-dos-recursos] [data-estado=vazio]").Count == 0);

        NaFila(t, () => t.Find($"[data-interruptor='{CatalogoDeRecursos.Dmed}']").Click());
        Esperar(t, () => t.Find($"[data-interruptor='{CatalogoDeRecursos.Dmed}']").GetAttribute("aria-checked") == "false");
        NaFila(t, () => t.Find("[data-acao=historico]").Click());
        Esperar(t, () => t.FindAll("[data-linha-do-historico]").Count == 1);
        t.Find("[data-linha-do-historico]").TextContent.Should().Contain("DMED").And.Contain("Produção: de herdado para desligado");

        // Nenhuma chave técnica como texto: as chaves com hífen só moram em atributos (data-…), nunca no que a pessoa lê.
        var texto = t.Find("[data-recursos]").TextContent + t.Find("[data-flutuante=historico-dos-recursos]").TextContent;
        CatalogoDeRecursos.Todos.Select(r => r.Chave).Where(c => c.Contains('-', StringComparison.Ordinal) && texto.Contains(c, StringComparison.Ordinal))
            .Should().BeEmpty("a tela fala o nome do recurso, não a chave");
        texto.Should().NotContain("{\"").And.NotContain("Production", "nem JSON nem o nome técnico do ambiente");
    }
}
