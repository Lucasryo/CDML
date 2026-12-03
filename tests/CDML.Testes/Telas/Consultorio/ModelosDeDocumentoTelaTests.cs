using Bunit;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio.Documentos;
using CDML.Web.Telas.Consultorio.Modelos;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// v105 (dono, 02/12/2026: "Vi que tem 'Meus modelos' mas não encontrei a parte de criar modelos"), sobre a prévia (relógio parado
/// em 12/11/2026, 10h; a prévia semeia o modelo da clínica "Repouso após procedimento"). O caminho de criar fica à vista: a primeira
/// aba de Meus modelos é a dos documentos, com "Novo modelo" no topo; a gestão cria os da clínica (antes caía num estado vazio);
/// Consultório › Documentos leva a "Criar modelo"; no documento, os do médico vêm antes dos da clínica, e o texto escrito vira modelo.
/// </summary>
public class ModelosDeDocumentoTelaTests : ContextoDasTelas
{
    private const string DaClinica = "[data-lista-de-escolha=nd-modelo] [data-grupo^='Da clínica'] .escolha-linha";
    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    [Fact]
    public void A_gestao_abre_Meus_modelos_e_cria_um_modelo_da_clinica()
    {
        VerComoMaster();
        var t = RenderComponent<MeusModelos>();
        Esperar(t, () => t.FindAll("[data-modelos-de-documento]").Count == 1);
        t.Markup.Should().NotContain("Os modelos são de cada profissional", "a gestão não cai mais no estado vazio");
        t.Find("[data-texto='Repouso após procedimento']").GetAttribute("data-da-clinica").Should().Be("sim");

        NaFila(t, () => t.Find("[data-acao=novo-texto]").Click());
        t.FindAll("[data-de-quem]").Should().BeEmpty("quem não é profissional só cria da clínica");
        t.FindAll("#mt-tipo option").Select(o => o.GetAttribute("value")).Should().Contain([nameof(TipoDeModeloDeTexto.Atestado), nameof(TipoDeModeloDeTexto.Receita),
            nameof(TipoDeModeloDeTexto.PedidoDeExame), nameof(TipoDeModeloDeTexto.Laudo), nameof(TipoDeModeloDeTexto.Encaminhamento), nameof(TipoDeModeloDeTexto.TermoDeConsentimento)])
            .And.NotContain(nameof(TipoDeModeloDeTexto.FraseDaEvolucao), "a frase da evolução é de cada médico");
        NaFila(t, () => t.Find("#mt-tipo").Change(nameof(TipoDeModeloDeTexto.PedidoDeExame)));
        NaFila(t, () => t.Find("#mt-nome").Input("Check-up anual"));
        NaFila(t, () => t.Find("#mt-texto").Input("Hemograma completo\nGlicemia de jejum"));
        NaFila(t, () => t.Find("[data-form-texto]").Submit());
        Esperar(t, () => t.FindAll("[data-grupo-texto=PedidoDeExame] [data-texto='Check-up anual']").Count == 1);
        t.Find("[data-texto='Check-up anual']").GetAttribute("data-da-clinica").Should().Be("sim");
        t.FindAll("[data-texto='Check-up anual'] [data-acao=editar-texto]").Should().ContainSingle("a gestão edita os da clínica");
    }

    [Fact]
    public void O_medico_ve_os_documentos_primeiro_com_Novo_modelo_e_nao_mexe_no_da_clinica()
    {
        VerComoProfissional();
        var t = RenderComponent<MeusModelos>();
        Esperar(t, () => t.FindAll("[data-modelos-de-documento]").Count == 1);
        t.FindAll(".segmentado--abas [role=tab]")[0].TextContent.Should().StartWith("Documentos e textos");
        t.Find("[data-modelos-de-documento] [data-acao=novo-texto]").TextContent.Should().Contain("Novo modelo");
        var daClinica = t.Find("[data-texto='Repouso após procedimento']");
        daClinica.TextContent.Should().Contain("Da clínica");
        daClinica.QuerySelectorAll("[data-acao=editar-texto], [data-acao=arquivar-texto]").Should().BeEmpty("o da clínica é da gestão");
    }

    [Fact]
    public void Criar_modelo_de_Documentos_abre_o_formulario_direto()
    {
        VerComoProfissional();
        var doc = RenderComponent<EmissaoDeDocumentos>();
        doc.Find("[data-acao=criar-modelo]").GetAttribute("href").Should().Be("consultorio/modelos?novo=1");

        Nav.NavigateTo("consultorio/modelos?novo=1");
        var t = RenderComponent<MeusModelos>();
        Esperar(t, () => t.FindAll("[data-form-texto]").Count == 1);
        t.Find("#mt-tipo option[selected]").GetAttribute("value").Should().Be(nameof(TipoDeModeloDeTexto.Atestado), "o documento mais comum vem primeiro");
    }

    [Fact]
    public async Task No_documento_o_modelo_da_clinica_vem_depois_e_o_texto_escrito_vira_modelo_do_medico()
    {
        VerComoProfissional();
        var docs = Services.GetRequiredService<IDocumentosNaTela>();
        (await docs.SalvarTextoAsync(null, new CDML.Aplicacao.Consultorio.ModeloDeTextoInformado(TipoDeModeloDeTexto.Atestado, "Meu atestado", "Afastado das atividades escolares."))).Ok.Should().BeTrue();
        var nome = (await Services.GetRequiredService<IConsultorioNaTela>().FilaAsync()).Linhas[0].Paciente;
        var t = RenderComponent<EmissaoDeDocumentos>();
        Esperar(t, () => t.FindAll($"tr[data-paciente='{nome}']").Count > 0);
        NaFila(t, () => t.Find($"tr[data-paciente='{nome}']").Click());
        Esperar(t, () => t.FindAll("[data-acao=novo-documento-do-paciente]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=novo-documento-do-paciente]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=novo-documento]").Count == 1);

        NaFila(t, () => t.Find("[data-grade-de-opcoes=nd-tipo] [data-valor=atestado]").Click());
        Esperar(t, () => t.FindAll(DaClinica).Count == 1);
        t.Find("[data-lista-de-escolha=nd-modelo] [data-grupo^='Meus modelos']").InnerHtml.Should().Contain("Meu atestado");
        t.Markup.IndexOf("data-grupo=\"Meus modelos", StringComparison.Ordinal).Should().BeLessThan(t.Markup.IndexOf("data-grupo=\"Da cl", StringComparison.Ordinal), "os do médico primeiro");
        NaFila(t, () => t.Find(DaClinica).Click());
        NaFila(t, () => t.Find("[data-fluxo=novo-documento] [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("#nd-texto").Count == 1);
        t.Find("#nd-texto").GetAttribute("value").Should().Be("Repouso relativo, sem esforço físico, pelo período indicado.");

        // O texto escrito vira modelo do médico, sem sair do fluxo.
        NaFila(t, () => t.Find("#nd-texto").Input("Afastado da academia por 7 dias."));
        NaFila(t, () => t.Find("[data-acao=salvar-como-modelo]").Click());
        t.FindAll("[data-modelo-da-clinica]").Should().BeEmpty("o médico guarda nos dele");
        NaFila(t, () => t.Find("#nd-nome-modelo").Input("Academia"));
        NaFila(t, () => t.Find("[data-acao=gravar-modelo]").Click());
        Esperar(t, () => t.FindAll("[data-salvar-como-modelo]").Count == 0);
        (await docs.ModelosAsync()).Textos.Should().Contain(m => m.Nome == "Academia" && m.Tipo == TipoDeModeloDeTexto.Atestado && !m.DaClinica
            && m.Texto == "Afastado da academia por 7 dias.");
    }
}
