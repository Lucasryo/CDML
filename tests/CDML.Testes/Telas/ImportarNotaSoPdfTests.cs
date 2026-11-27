using Bunit;
using CDML.Aplicacao.Financeiro.Notas;
using CDML.Web.Contratos;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using PreviaDaImportacao = CDML.Aplicacao.Financeiro.Notas.PreviaDaImportacao;

namespace CDML.Testes.Telas;

/// <summary>
/// Rodada v86 (dono: "muitas vezes a clínica só tem o PDF"): o PDF sozinho entra, nunca trava. A prévia abre os campos da nota do PDF
/// com o selo "lido do PDF" ou "preencher"; o Importar só pede quem, valor e vencimento; a nota pode ficar de fora. A leitura do PDF é
/// do serviço (Financeiro): aqui um dublê devolve a prévia e guarda as escolhas que a tela mandou.
/// </summary>
public class ImportarNotaSoPdfTests : ContextoDasTelas
{
    private const string Lida = "lote › danfse-77.pdf";
    private const string Escaneada = "escaneada.pdf";

    private static NotaNaPrevia DoPdf(string arquivo, OrigemDaNota origem, AcaoDaImportacao acao, DirecaoDaNota? direcao, string? nome, string? cnpj,
        decimal? valor, DateOnly? emissao, string? numero, IReadOnlyList<CampoDaNota> lidos) =>
        new(arquivo, arquivo, acao, null, origem == OrigemDaNota.Pdf ? TipoDeNota.NFSe : null, direcao, null, numero, null, emissao, valor, cnpj, nome, null,
            [], null, null, null, null, origem, lidos, valor, null);

    private static readonly PreviaDaImportacao Previa = new(
        [
            DoPdf(Lida, OrigemDaNota.Pdf, AcaoDaImportacao.CriarContaAPagar, DirecaoDaNota.Compra, "Laboratório Fictício Alfa Ltda", "11222333000181", 1250.40m,
                new DateOnly(2026, 11, 20), "77", [CampoDaNota.Direcao, CampoDaNota.Contraparte, CampoDaNota.Valor, CampoDaNota.Emissao, CampoDaNota.Numero]),
            DoPdf(Escaneada, OrigemDaNota.PdfSemTexto, AcaoDaImportacao.Completar, null, null, null, null, null, null, []),
        ], 2, 0, []);

    private sealed class NotasDuble : INotasFiscaisNaTela
    {
        public IReadOnlyList<EscolhaDaNota>? Escolhas { get; private set; }

        public Task<PreviaDasNotasNaTela> PreverAsync(IReadOnlyList<ArquivoEnviado> arquivos, CancellationToken ct = default) =>
            Task.FromResult(new PreviaDasNotasNaTela(ResultadoDaAcao.Feito("ok"), Previa));

        public Task<ResultadoDaAcao> ImportarAsync(IReadOnlyList<ArquivoEnviado> arquivos, IReadOnlyList<EscolhaDaNota>? escolhas, CancellationToken ct = default)
        {
            Escolhas = escolhas;
            return Task.FromResult(ResultadoDaAcao.Feito("1 nota importada."));
        }

        public Task<IReadOnlyList<NotaDaConta>> DaContaAsync(Guid tituloId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<NotaDaConta>>([]);

        public Task<ExportacaoNaTela> ExportarAsync(ExportacaoDeNotas pedido, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<ArquivoGerado?> BaixarAsync(Guid anexoId, CancellationToken ct = default) => Task.FromResult<ArquivoGerado?>(null);
    }

    private (IRenderedComponent<ImportarNotas> Tela, NotasDuble Notas) AbrirComOPdf()
    {
        var notas = new NotasDuble();
        Services.AddSingleton<INotasFiscaisNaTela>(notas);
        var t = RenderComponent<ImportarNotas>(p => p.Add(x => x.Aberto, true));
        var entrada = t.FindComponent<InputFile>();
        NaFila(t, () => entrada.UploadFiles(InputFileContent.CreateFromText("%PDF-1.4", "danfse-77.pdf")));
        Esperar(t, () => t.FindAll("[data-previa-notas] li").Count == 2);
        return (t, notas);
    }

    private static string Selo(IRenderedComponent<ImportarNotas> t, string id) =>
        t.Find($"label[for='{id}'] [data-selo-do-campo]").TextContent;

    [Fact]
    public void O_pdf_sozinho_entra_com_a_orientacao_no_lugar_da_recusa_e_os_campos_editaveis_com_o_selo()
    {
        var (t, _) = AbrirComOPdf();

        t.Find("[data-orientacao-pdf]").TextContent.Trim().Should().EndWith("Lemos o PDF. Confira os dados; o XML, se tiver, deixa tudo automático.");
        t.Markup.Should().NotContain("envie o XML junto", "o PDF sozinho não é recusado");
        t.FindAll("[data-campos-da-nota]").Should().HaveCount(2, "cada nota do PDF abre os campos para conferir");

        Selo(t, "nf-0-quem").Should().Be("lido do PDF");
        Selo(t, "nf-0-valor").Should().Be("lido do PDF");
        Selo(t, "nf-0-venc").Should().Be("preencher", "o vencimento não veio no PDF e é preciso para criar a conta");
        t.Find("#nf-0-quem").GetAttribute("value").Should().Be("Laboratório Fictício Alfa Ltda");

        Selo(t, "nf-1-quem").Should().Be("preencher", "o escaneado vem todo em branco");
        Selo(t, "nf-1-valor").Should().Be("preencher");
        t.Find("[data-origem=PdfSemTexto] [data-motivo]").TextContent.Should().Contain("escaneado");
        t.Find("[data-acao=confirmar-importar]").TextContent.Should().Be("Importar 2 notas");
    }

    [Fact]
    public void Importar_so_pede_quem_valor_e_vencimento_e_a_nota_pode_ficar_de_fora()
    {
        var (t, notas) = AbrirComOPdf();

        NaFila(t, () => t.Find("[data-acao=confirmar-importar]").Click());
        Esperar(t, () => t.FindAll("[data-recusa]").Count == 1);
        notas.Escolhas.Should().BeNull("com falta, nada vai ao serviço");
        t.Find("#nf-0-venc-erro").TextContent.Should().Contain("vencimento");
        t.FindAll("#nf-0-valor-erro, #nf-0-quem-erro, #nf-0-numero-erro, #nf-0-emissao-erro").Should().BeEmpty("só falta o vencimento na nota lida");
        t.FindAll("#nf-1-quem-erro, #nf-1-valor-erro, #nf-1-venc-erro, #nf-1-direcao-erro").Should().HaveCount(4);

        // Mudar o valor lido tira o selo "lido do PDF" (agora é da pessoa); preencher o vencimento tira o erro.
        NaFila(t, () => t.Find("#nf-0-valor").Change("1.300,00"));
        t.FindAll("label[for='nf-0-valor'] [data-selo-do-campo]").Should().BeEmpty();
        NaFila(t, () => t.Find("#nf-0-venc").Change("10/12/2026"));
        t.FindAll("#nf-0-venc-erro").Should().BeEmpty();

        NaFila(t, () => t.FindAll("[data-acao=deixar-de-fora]")[1].Click());
        t.Find("[data-acao=confirmar-importar]").TextContent.Should().Be("Importar 1 nota");
        NaFila(t, () => t.Find("[data-acao=confirmar-importar]").Click());
        Esperar(t, () => notas.Escolhas is not null);

        var lida = notas.Escolhas!.Single(e => e.Chave == Lida);
        lida.Should().Match<EscolhaDaNota>(e => e.Importar && e.Direcao == DirecaoDaNota.Compra && e.Valor == 1300m
            && e.Vencimento == new DateOnly(2026, 12, 10) && e.ContraparteDocumento == "11222333000181" && e.Numero == "77");
        notas.Escolhas!.Single(e => e.Chave == Escaneada).Importar.Should().BeFalse("deixada de fora, não trava as outras");
    }
}
