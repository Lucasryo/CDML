using Bunit;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// O termo de dados (LGPD) e os documentos administrativos na ficha do paciente, sobre a prévia (o motor de verdade com dados
/// fictícios): José Roberto tem o termo aceito e dois documentos; quem não tem termo registra o aceite; o arquivo fora do formato é
/// recusado com a frase do que fazer; a folha do termo sai com nome e CPF.
/// </summary>
public class TermoEDocumentosTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Pacientes> FichaDe(string nome)
    {
        var t = RenderComponent<Pacientes>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        NaFila(t, () => NaLista(t, "tr[data-linha]", l => l.TextContent.Contains(nome, StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-termo-e-documentos]").Count == 1);
        return t;
    }

    [Fact]
    public void Ficha_mostra_o_termo_aceito_com_quem_e_quando_e_os_documentos_digitalizados()
    {
        var t = FichaDe("José Roberto Alves");

        t.Find("[data-termo]").GetAttribute("data-termo").Should().Be("aceito");
        t.Find("[data-termo-aceito]").TextContent.Should().Contain("Joana Matos");
        t.FindAll("[data-acao=aceitar-termo]").Should().BeEmpty("o termo já está aceito");
        t.FindAll("[data-acao=revogar-termo]").Should().ContainSingle();
        var docs = t.FindAll("[data-documentos-do-paciente] li[data-documento]");
        docs.Should().HaveCount(2);
        docs[0].TextContent.Should().Contain("Pedido médico de fora", "o mais recente primeiro");
        docs[1].TextContent.Should().Contain("Identidade");
        t.Find("[data-acao=imprimir-termo]").GetAttribute("href").Should().MatchRegex("^recepcao/pacientes/[0-9a-f-]{36}/termo$");
    }

    [Fact]
    public void Sem_termo_a_recepcao_registra_o_aceite_e_a_ficha_mostra_quem_registrou()
    {
        var t = FichaDe("Rui Valadares Neto");
        t.Find("[data-termo]").GetAttribute("data-termo").Should().Be("sem");
        t.Find("[data-sem-documentos]").TextContent.Should().Be("Nenhum documento digitalizado.");

        NaFila(t, () => t.Find("[data-acao=aceitar-termo]").Click());
        // R33: pergunta antes de gravar o aceite (o paciente leu e assinou?); não é ato de perigo: o aceite se revoga.
        var dialogos = Services.GetRequiredService<CDML.Web.Design.Dialogos>();
        Esperar(t, () => dialogos.Atual is not null);
        NaFila(t, () => dialogos.Responder(true));
        Esperar(t, () => t.FindAll("[data-termo=aceito]").Count == 1);
        t.Find("[data-termo-aceito]").TextContent.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void R33_o_aceite_so_grava_depois_de_confirmar()
    {
        var t = FichaDe("Rui Valadares Neto");
        var dialogos = Services.GetRequiredService<CDML.Web.Design.Dialogos>();

        NaFila(t, () => t.Find("[data-acao=aceitar-termo]").Click());
        Esperar(t, () => dialogos.Atual is not null);
        dialogos.Atual!.Titulo.Should().Be("Registrar o aceite do termo?");
        NaFila(t, () => dialogos.Responder(false));

        t.Find("[data-termo]").GetAttribute("data-termo").Should().Be("sem", "sem confirmar, nada se grava");
    }

    [Fact]
    public void Arquivo_fora_do_formato_e_recusado_com_o_que_fazer_e_o_pdf_entra_na_lista()
    {
        var t = FichaDe("Rui Valadares Neto");
        var arquivo = t.FindComponent<InputFile>();

        NaFila(t, () => arquivo.UploadFiles(InputFileContent.CreateFromText("não é documento", "planilha.xlsx")));
        Esperar(t, () => t.FindAll("[data-erro-arquivo]").Count == 1);
        t.Find("[data-erro-arquivo]").TextContent.Should().Contain("Anexe PDF, JPG ou PNG");

        NaFila(t, () => t.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("%PDF fictício", "rg-rui.pdf")));
        Esperar(t, () => t.FindAll("[data-documentos-do-paciente] li[data-documento]").Count == 1);
        t.Find("[data-documentos-do-paciente] li[data-documento]").TextContent.Should().Contain("Identidade");
        t.FindAll("[data-erro-arquivo]").Should().BeEmpty();
    }

    [Fact]
    public void Folha_do_termo_sai_com_nome_cpf_texto_e_linha_de_assinatura()
    {
        var ficha = FichaDe("José Roberto Alves");
        var href = ficha.Find("[data-acao=imprimir-termo]").GetAttribute("href")!;
        var id = Guid.Parse(href.Split('/')[2]);

        var folha = RenderComponent<TermoDeDadosParaImprimir>(p => p.Add(x => x.Id, id));
        Esperar(folha, () => folha.FindAll("[data-termo-para-imprimir]").Count == 1);
        folha.Find("[data-nome]").TextContent.Should().Be("José Roberto Alves");
        folha.Find("[data-cpf]").TextContent.Should().NotBeNullOrWhiteSpace();
        folha.Find("[data-texto-do-termo]").TextContent.Should().Contain("revogação");
        folha.FindAll("[data-aceite-registrado]").Should().ContainSingle();
        folha.Find(".declaracao__assina").TextContent.Should().Contain("Assinatura do paciente");
    }
}
