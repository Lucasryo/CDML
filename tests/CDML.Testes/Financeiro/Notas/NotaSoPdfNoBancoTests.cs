using CDML.Aplicacao.Financeiro.Notas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Financeiro.Notas.NotasDeExemplo;
using static CDML.Testes.Financeiro.Notas.PdfsDeExemplo;

namespace CDML.Testes.Financeiro.Notas;

/// <summary>
/// Rodada v86 num PostgreSQL de verdade (PDFs fictícios gerados no teste): o PDF sozinho entra, nunca há trava. A prévia diz o que foi
/// lido; o que falta a pessoa preenche; a duplicidade é pela chave ou por número + CNPJ; o XML que chega depois completa e confere.
/// </summary>
public class NotaSoPdfNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 20);
    private static readonly Guid RenataId = Guid.NewGuid();
    private static readonly string Cpf = RecepcaoNoBancoTests.Cpf("518237469");

    private static async Task<AmbienteComBanco> AmbienteAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.ContaAsync("Banco · conta movimento");
        a.Usuario.Entrar("Renata Gestora", UsuarioFalso.TodasAsPermissoes, RenataId);
        var banco = a.Banco();
        var config = ConfiguracaoDoFinanceiro.Padrao();
        config.DefinirRecebedor(null, null, null, Clinica, null);
        banco.Add(config);
        await banco.SaveChangesAsync();
        return a;
    }

    [FatoComBanco]
    public async Task So_o_PDF_entra_com_o_que_foi_lido_o_resto_se_preenche_e_o_lote_nunca_cai()
    {
        await using var a = await AmbienteAsync();
        var danfe = DANFE(Fornecedor, "Distribuidora Exemplo de Materiais Ltda", Clinica, 123, 1234.56m);
        var danfse = DANFSe(Clinica, "Clínica Exemplo", Cpf, "Paciente Exemplo PDF", 77, 350m, 340m);
        var arquivos = new List<ArquivoEnviado>
        {
            new("danfe-123.pdf", danfe),
            new("danfse-77.pdf", danfse),
            new("escaneado.pdf", Escaneado()),
            new("corrompido.pdf", Corrompido()),
            new("nao-e-pdf.pdf", Zip(("a.xml", Bytes("<a/>")))),
        };

        var notas = a.Servico<IServicoDeNotasFiscais>();
        var previa = (await notas.PreverAsync(arquivos)).Valor!;
        NotaNaPrevia N(string arquivo) => previa.Notas.Single(n => n.Arquivo == arquivo);

        N("danfe-123.pdf").Should().Match<NotaNaPrevia>(n => n.Acao == AcaoDaImportacao.CriarContaAPagar && n.Origem == OrigemDaNota.Pdf && n.Direcao == DirecaoDaNota.Compra
            && n.Chave == ChaveNFeValida(Fornecedor, 123) && n.Valor == 1234.56m && n.VencimentoDaConta == new DateOnly(2026, 12, 10)
            && n.ContraparteDocumento == Fornecedor && n.ContraparteNome == "Distribuidora Exemplo de Materiais Ltda" && n.CategoriaSugeridaId != null && n.ArquivoPdf == "danfe-123.pdf");
        N("danfe-123.pdf").LidosDoPdf.Should().BeEquivalentTo([CampoDaNota.Chave, CampoDaNota.Numero, CampoDaNota.Serie, CampoDaNota.Emissao, CampoDaNota.Valor,
            CampoDaNota.ValorBruto, CampoDaNota.Vencimento, CampoDaNota.Contraparte, CampoDaNota.Direcao]);
        N("danfse-77.pdf").Should().Match<NotaNaPrevia>(n => n.Acao == AcaoDaImportacao.CriarContaAReceber && n.Direcao == DirecaoDaNota.Emitida && n.Valor == 340m
            && n.ValorBruto == 350m && n.Vencimento == null && n.Parcelas.Count == 0 && n.ContraparteDocumento == Cpf && n.Motivo == "Lemos o PDF. Falta preencher: vencimento.");
        N("danfse-77.pdf").LidosDoPdf.Should().NotContain(CampoDaNota.Vencimento);
        N("escaneado.pdf").Should().Match<NotaNaPrevia>(n => n.Acao == AcaoDaImportacao.Completar && n.Origem == OrigemDaNota.PdfSemTexto && n.Referencia == "escaneado.pdf"
            && n.Tipo == null && n.Valor == null && n.ContraparteNome == null && n.LidosDoPdf!.Count == 0);
        N("corrompido.pdf").Should().Match<NotaNaPrevia>(n => n.Acao == AcaoDaImportacao.Completar && n.Origem == OrigemDaNota.PdfSemTexto, "danificado entra em branco, o lote segue");
        N("nao-e-pdf.pdf").Should().Match<NotaNaPrevia>(n => n.Acao == AcaoDaImportacao.Ilegivel && n.Motivo!.Contains("Não é um PDF"));
        previa.Avisos.Should().BeEmpty();
        (previa.Novas, previa.Ignoradas).Should().Be((4, 1));

        // O que falta vem na escolha. O corrompido diz a direção mas não diz quem, valor nem vencimento: só ele é recusado.
        var r = await notas.ImportarAsync(arquivos,
        [
            new EscolhaDaNota(N("danfse-77.pdf").Referencia, Vencimento: new DateOnly(2026, 12, 5)),
            new EscolhaDaNota("escaneado.pdf", Direcao: DirecaoDaNota.Compra, ContraparteNome: "Fornecedor Escaneado Exemplo", Valor: 75m, Vencimento: new DateOnly(2026, 12, 1),
                Emissao: new DateOnly(2026, 11, 18), Numero: "4567"),
            new EscolhaDaNota("corrompido.pdf", Direcao: DirecaoDaNota.Compra),
        ]);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Importadas.Should().HaveCount(3, string.Join(" | ", r.Valor.Recusadas.Select(x => x.Chave + ": " + x.Motivo)));
        r.Valor.Recusadas.Should().ContainSingle().Which.Should().Be(new NotaRecusada("corrompido.pdf", "Falta preencher quem, valor e vencimento para criar a conta."));

        var banco = a.Banco();
        var doDanfe = await banco.Set<NotaFiscalImportada>().SingleAsync(n => n.Chave == ChaveNFeValida(Fornecedor, 123));
        (doDanfe.Tipo, doDanfe.Numero, doDanfe.Valor, doDanfe.XmlAnexoId, doDanfe.SoDoPdf).Should().Be((TipoDaNotaImportada.NFe, "123", 1234.56m, null, true));
        var contaDoDanfe = await banco.Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.Id == doDanfe.TituloId);
        (contaDoDanfe.Natureza, contaDoDanfe.Parcelas.Single().Valor, contaDoDanfe.Parcelas.Single().Vencimento).Should().Be((NaturezaDoTitulo.Pagar, 1234.56m, new DateOnly(2026, 12, 10)));
        (await banco.Set<Anexo>().SingleAsync(x => x.Id == doDanfe.PdfAnexoId)).NomeOriginal.Should().Be("danfe-123.pdf");

        var doDanfse = await banco.Set<NotaFiscalImportada>().SingleAsync(n => n.Chave == ChaveNFSe(Clinica, 77));
        var contaDoDanfse = await banco.Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.Id == doDanfse.TituloId);
        (contaDoDanfse.Natureza, contaDoDanfse.Parcelas.Single().Valor, contaDoDanfse.Parcelas.Single().Vencimento).Should().Be((NaturezaDoTitulo.Receber, 340m, new DateOnly(2026, 12, 5)));
        (await banco.Set<Contraparte>().SingleAsync(c => c.Id == contaDoDanfse.ContraparteId)).Documento.Should().Be(Cpf);

        var doEscaneado = await banco.Set<NotaFiscalImportada>().SingleAsync(n => n.Chave.StartsWith("pdf:"));
        (doEscaneado.Tipo, doEscaneado.Numero, doEscaneado.Emissao, doEscaneado.Valor).Should().Be((TipoDaNotaImportada.NaoIdentificada, "4567", new DateOnly(2026, 11, 18), 75m));
        (await banco.Set<Contraparte>().SingleAsync(c => c.Nome == "Fornecedor Escaneado Exemplo")).Tipo.Should().Be(TipoDeContraparte.Fornecedor);

        // De novo, os mesmos PDFs: nada duplica (chave de acesso, e o arquivo no escaneado).
        var deNovo = (await notas.PreverAsync(arquivos)).Valor!;
        deNovo.Notas.Where(n => n.Arquivo is "danfe-123.pdf" or "danfse-77.pdf" or "escaneado.pdf").Should().OnlyContain(n => n.Acao == AcaoDaImportacao.JaImportada);
    }

    [FatoComBanco]
    public async Task O_XML_que_chega_depois_completa_a_nota_do_PDF_e_avisa_o_que_nao_confere()
    {
        await using var a = await AmbienteAsync();
        var notas = a.Servico<IServicoDeNotasFiscais>();

        // O PDF do laboratório sem chave (duplicidade por número + CNPJ) e o DANFE com chave.
        var lab = DANFSe(Laboratorio, "Laboratório Exemplo de Análises", Clinica, "Clínica Exemplo", 55, 200m, 200m, emissao: "11/11/2026 10:00:00", comChave: false);
        var danfe = DANFE(Fornecedor, "Distribuidora Exemplo de Materiais Ltda", Clinica, 123, 300m);
        var r = await notas.ImportarAsync([new("lab-55.pdf", lab), new("danfe-123.pdf", danfe)],
            [new EscolhaDaNota($"nfse:{Laboratorio}:55", Vencimento: new DateOnly(2026, 12, 15))]);
        r.Valor!.Importadas.Should().HaveCount(2, string.Join(" | ", r.Valor.Recusadas.Select(x => x.Chave + ": " + x.Motivo)));

        // Prova negativa da duplicidade: outro arquivo (outro texto) com o mesmo número e CNPJ do emitente não entra de novo.
        var mesmoNumero = DANFSe(Laboratorio, "Laboratório Exemplo de Análises (2ª via)", Clinica, "Clínica Exemplo", 55, 200m, 200m, emissao: "13/11/2026 10:00:00", comChave: false);
        (await notas.PreverAsync([new("lab-55-segunda-via.pdf", mesmoNumero)])).Valor!.Notas.Single().Acao.Should().Be(AcaoDaImportacao.JaImportada);

        // Chegam os XML: o do laboratório confere; o da NF-e diz outro valor (a conta não muda sozinha; a prévia avisa).
        var xmls = new List<ArquivoEnviado> { new("lab-55.xml", Bytes(NFSeAbrasf(Laboratorio, Clinica, 55, 200m))), new("nfe-123.xml", Bytes(NFe(Fornecedor, Clinica, 123, 310m, chave: ChaveNFeValida(Fornecedor, 123)))) };
        var previa = (await notas.PreverAsync(xmls)).Valor!;
        previa.Notas.Single(n => n.Arquivo == "lab-55.xml").Should().Match<NotaNaPrevia>(n => n.Acao == AcaoDaImportacao.LigarAContaExistente
            && n.Motivo == "O XML confere com o que foi lançado pelo PDF." && n.ContaExistente!.StartsWith("Completa a nota que entrou só pelo PDF"));
        var daNFe = previa.Notas.Single(n => n.Arquivo == "nfe-123.xml");
        daNFe.Acao.Should().Be(AcaoDaImportacao.LigarAContaExistente);
        daNFe.Motivo.Should().Contain("não confere").And.Contain("valor R$").And.Contain("310,00").And.NotContain("emissão", "a data bate");

        var completou = await notas.ImportarAsync(xmls);
        completou.Valor!.Importadas.Should().HaveCount(2).And.OnlyContain(x => x.Acao == AcaoDaImportacao.LigarAContaExistente && !x.ContraparteCriada);

        var banco = a.Banco();
        (await banco.Set<NotaFiscalImportada>().CountAsync()).Should().Be(2, "o XML completou, não criou nota nova");
        var nfe = await banco.Set<NotaFiscalImportada>().SingleAsync(n => n.Chave == ChaveNFeValida(Fornecedor, 123));
        (nfe.Valor, nfe.SoDoPdf, nfe.PdfAnexoId is not null).Should().Be((310m, false, true));
        (await banco.Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.Id == nfe.TituloId)).Parcelas.Sum(p => p.Valor).Should().Be(300m, "dinheiro se corrige na conta, com trilha");
        (await banco.Set<Titulo>().CountAsync()).Should().Be(2);
        (await banco.Set<NotaFiscalImportada>().SingleAsync(n => n.Chave == $"nfse:{Laboratorio}:55")).SoDoPdf.Should().BeFalse();

        // O XML de novo: agora é "já importada".
        (await notas.PreverAsync(xmls)).Valor!.Notas.Should().OnlyContain(n => n.Acao == AcaoDaImportacao.JaImportada);
    }
}
