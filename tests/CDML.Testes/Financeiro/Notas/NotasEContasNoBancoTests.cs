using System.IO.Compression;
using System.Text;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Contas;
using CDML.Aplicacao.Financeiro.Notas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Financeiro.Notas.NotasDeExemplo;

namespace CDML.Testes.Financeiro.Notas;

/// <summary>
/// Rodada v84 num PostgreSQL de verdade (dados fictícios): importar notas (prévia, contraparte na hora, parcelas pelas duplicatas, XML e
/// PDF anexados, chave única), exportar para o contador e as contas a pagar/receber simples (abas, 1 clique, desfazer).
/// </summary>
public class NotasEContasNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 20);
    private static readonly Guid RenataId = Guid.NewGuid();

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
    public async Task Importar_compra_e_emitida_com_previa_anexos_e_sem_duplicar()
    {
        await using var a = await AmbienteAsync();
        var paciente = await a.ContraparteAsync("Paciente Exemplo Nota");
        // O tomador já tem a conta a receber da consulta (mesmo valor): a nota emitida liga nela.
        var cpf = RecepcaoNoBancoTests.Cpf("518237469");
        {
            var banco = a.Banco();
            var c = await banco.Set<Contraparte>().SingleAsync(x => x.Id == paciente);
            c.DefinirIdentificacao(c.Nome, null, cpf);
            await banco.SaveChangesAsync();
        }

        var (contaDaConsulta, _) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta", null, await a.CategoriaAsync("1.01"), new DateOnly(2026, 11, 1),
            [new ParcelaInformada(350m, new DateOnly(2026, 11, 12))]));

        var compra = NFe(Fornecedor, Clinica, 123, 300m, [("2026-12-10", 150m), ("2027-01-10", 150m)]);
        var arquivos = new List<ArquivoEnviado>
        {
            new("lote.zip", Zip(("nfe-123.xml", Bytes(compra)), ("nfe-123.pdf", Pdf("123")))),
            new("laboratorio.xml", Bytes(NFSeAbrasf(Laboratorio, Clinica, 55, 200m))),
            new("cancelada.xml", Bytes(NFe(Fornecedor, Clinica, 124, 80m, cStat: "101"))),
            new("de-outro.xml", Bytes(NFe(Fornecedor, Outra, 125, 90m))),
            new("emitida.xml", Bytes(NFSeNacional(Clinica, cpf, "Paciente Exemplo Nota", 77, 350m))),
            new("emitida-nova.xml", Bytes(NFSeNacional(Clinica, RecepcaoNoBancoTests.Cpf("518237470"), "Tomador Novo Exemplo", 78, 120m))),
            new("sobra.pdf", Pdf("sem xml")),
        };

        var notas = a.Servico<IServicoDeNotasFiscais>();
        var previa = await notas.PreverAsync(arquivos);
        previa.Sucesso.Should().BeTrue(previa.Mensagem);
        var p = previa.Valor!;
        NotaNaPrevia N(string chaveOuArquivo) => p.Notas.Single(n => n.Chave == chaveOuArquivo || n.Arquivo == chaveOuArquivo);
        N(ChaveNFe(Fornecedor, 123)).Should().Match<NotaNaPrevia>(n => n.Acao == AcaoDaImportacao.CriarContaAPagar && n.ArquivoPdf == "lote.zip › nfe-123.pdf"
            && n.ContraparteId == null && n.ContraparteNome == "Distribuidora Exemplo de Materiais Ltda" && n.CategoriaSugerida == "8.99 Outras despesas" && n.Parcelas.Count == 2);
        N($"nfse:{Laboratorio}:55").Acao.Should().Be(AcaoDaImportacao.CriarContaAPagar);
        N(ChaveNFe(Fornecedor, 124)).Acao.Should().Be(AcaoDaImportacao.Cancelada);
        N("de-outro.xml").Should().Match<NotaNaPrevia>(n => n.Acao == AcaoDaImportacao.Ilegivel && n.Motivo!.Contains("não é da clínica"));
        N("emitida.xml").Should().Match<NotaNaPrevia>(n => n.Acao == AcaoDaImportacao.LigarAContaExistente && n.ContaExistenteId == contaDaConsulta && n.ContraparteId == paciente);
        N("emitida-nova.xml").Acao.Should().Be(AcaoDaImportacao.CriarContaAReceber);
        // Rodada v86: o PDF sem o XML entra (aqui o "PDF" fictício não tem texto: tudo em branco, a pessoa diz de quem é).
        N("sobra.pdf").Should().Match<NotaNaPrevia>(n => n.Acao == AcaoDaImportacao.Completar && n.Origem == OrigemDaNota.PdfSemTexto && n.Direcao == null
            && n.Valor == null && n.LidosDoPdf!.Count == 0 && n.ArquivoPdf == "sobra.pdf");
        (p.Novas, p.Ignoradas).Should().Be((5, 2));
        p.Avisos.Should().BeEmpty("a recusa \"PDF sem o XML\" saiu: o PDF sozinho entra");
        (await a.Banco().Set<NotaFiscalImportada>().CountAsync()).Should().Be(0, "a prévia não grava nada");

        var r = await notas.ImportarAsync(arquivos);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Importadas.Should().HaveCount(4, string.Join(" | ", r.Valor.Recusadas.Select(x => x.Chave + ": " + x.Motivo)));
        r.Valor.Recusadas.Should().ContainSingle("só o PDF sem texto, que ninguém completou, fica de fora; o resto do lote entra")
            .Which.Should().Match<NotaRecusada>(x => x.Chave == "sobra.pdf" && x.Motivo.Contains("compra"));

        var banco2 = a.Banco();
        var notaDaCompra = await banco2.Set<NotaFiscalImportada>().SingleAsync(n => n.Chave == ChaveNFe(Fornecedor, 123));
        var titulo = await banco2.Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.Id == notaDaCompra.TituloId);
        (titulo.Natureza, titulo.Documento, titulo.Origem, titulo.Parcelas.Count).Should().Be((NaturezaDoTitulo.Pagar, "123", OrigemDoTitulo.Importacao, 2));
        titulo.Parcelas.OrderBy(x => x.Numero).Select(x => (x.Vencimento, x.Valor)).Should().Equal((new DateOnly(2026, 12, 10), 150m), (new DateOnly(2027, 1, 10), 150m));
        var fornecedor = await banco2.Set<Contraparte>().SingleAsync(c => c.Id == titulo.ContraparteId);
        (fornecedor.Tipo, fornecedor.Documento).Should().Be((TipoDeContraparte.Fornecedor, Fornecedor));
        var anexos = await banco2.Set<Anexo>().Where(x => x.Dono == DonoDoAnexo.Titulo && x.DonoId == titulo.Id).ToListAsync();
        anexos.Select(x => x.NomeOriginal).Should().BeEquivalentTo(["nfe-123.xml", "nfe-123.pdf"]);
        (notaDaCompra.XmlAnexoId, notaDaCompra.PdfAnexoId).Should().Be((anexos.Single(x => x.NomeOriginal.EndsWith(".xml", StringComparison.Ordinal)).Id, anexos.Single(x => x.NomeOriginal.EndsWith(".pdf", StringComparison.Ordinal)).Id));
        (await banco2.Set<NotaFiscalImportada>().SingleAsync(n => n.Numero == "77")).TituloId.Should().Be(contaDaConsulta, "ligada à conta que já existia, sem conta nova");
        (await banco2.Set<Titulo>().CountAsync(t => t.ContraparteId == paciente)).Should().Be(1);
        (await notas.DaContaAsync(titulo.Id)).Should().ContainSingle().Which.PdfAnexoId.Should().Be(notaDaCompra.PdfAnexoId);

        // De novo, os mesmos arquivos: nada duplica.
        var deNovo = (await notas.PreverAsync(arquivos)).Valor!;
        deNovo.Notas.Where(n => n.Chave is not null && n.Acao != AcaoDaImportacao.Cancelada && n.Acao != AcaoDaImportacao.Ilegivel)
            .Should().OnlyContain(n => n.Acao == AcaoDaImportacao.JaImportada && n.Motivo!.StartsWith("Já importada em", StringComparison.Ordinal));
        (await notas.ImportarAsync(arquivos)).Valor!.Importadas.Should().BeEmpty();
        (await a.Banco().Set<NotaFiscalImportada>().CountAsync()).Should().Be(4);
    }

    [FatoComBanco]
    public async Task Exportar_para_o_contador_traz_o_csv_e_os_xml_e_pdf_do_periodo()
    {
        await using var a = await AmbienteAsync();
        var notas = a.Servico<IServicoDeNotasFiscais>();
        var importacao = await notas.ImportarAsync([new ArquivoEnviado("nfe-123.xml", Bytes(NFe(Fornecedor, Clinica, 123, 300m))), new ArquivoEnviado("nfe-123.pdf", Pdf("123")),
            new ArquivoEnviado("lab.xml", Bytes(NFSeAbrasf(Laboratorio, Clinica, 55, 200m)))]);
        importacao.Valor!.Importadas.Should().HaveCount(2, string.Join(" | ", importacao.Valor.Recusadas.Select(x => x.Chave + ": " + x.Motivo)));

        var r = await notas.ExportarAsync(new ExportacaoDeNotas(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), NotasParaExportar.APagar));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.NomeDoArquivo.Should().Be("notas-2026-11-01-a-2026-11-30.zip");
        using var zip = new ZipArchive(new MemoryStream(r.Valor.Conteudo), ZipArchiveMode.Read);
        var chave = ChaveNFe(Fornecedor, 123);
        zip.Entries.Select(e => e.FullName).Should().BeEquivalentTo(["notas.csv", $"a-pagar/{chave}.xml", $"a-pagar/{chave}.pdf", $"a-pagar/nfse-{Laboratorio}-55.xml"]);
        using var leitor = new StreamReader(zip.GetEntry("notas.csv")!.Open(), Encoding.UTF8);
        var csv = await leitor.ReadToEndAsync();
        csv.Should().Contain(chave).And.Contain("Distribuidora Exemplo de Materiais Ltda").And.Contain("300,00").And.Contain("Em aberto");
        (await notas.ExportarAsync(new ExportacaoDeNotas(new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 1)))).Campo.Should().Be("ate");
    }

    [FatoComBanco]
    public async Task Busca_por_nome_acha_com_e_sem_acento_e_a_sugestao_segue_o_ultimo_pagamento_da_pessoa()
    {
        await using var a = await AmbienteAsync();
        var contas = a.Servico<IServicoDasContasSimples>();
        var joao = await a.ContraparteAsync("João Exemplo Acentuado", TipoDeContraparte.Fornecedor);
        var outro = await a.ContraparteAsync("Fornecedor Exemplo Comum", TipoDeContraparte.Fornecedor);
        (await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Pagar, joao, 100m, Hoje.AddDays(5), Descricao: "Material 100% fictício", Parcelas: 2))).Sucesso.Should().BeTrue();
        (await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Pagar, outro, 60m, Hoje.AddDays(5), Descricao: "Material 1000 fictício"))).Sucesso.Should().BeTrue();

        // Sem depender da collation do banco: com acento, sem acento, em qualquer caixa.
        foreach (var busca in new[] { "joão", "João", "joao", "JOAO", "JOÃO", "acentuado" })
        {
            (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar, Busca: busca))).Linhas.Select(l => l.Quem).Distinct()
                .Should().Equal(["João Exemplo Acentuado"], $"a busca \"{busca}\" acha o João");
        }

        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar, Busca: "100%"))).Linhas.Select(l => l.Quem).Distinct()
            .Should().Equal(["João Exemplo Acentuado"], "o % do termo vale literalmente");
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar, Busca: "100_"))).Linhas.Should().BeEmpty("o _ do termo vale literalmente");

        // A sugestão de conta segue o pagamento MAIS RECENTE da pessoa (só ele sai do banco).
        var segunda = await a.ContaAsync("Banco · segunda conta");
        var parcelas = (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar, Busca: "joao"))).Linhas.OrderBy(l => l.Parcela).ToList();
        a.Relogio.Hora = new TimeOnly(10, 0);
        (await contas.PagarAsync(parcelas[0].ParcelaId, Guid.NewGuid(), segunda)).Sucesso.Should().BeTrue();
        (await contas.SugerirAsync(NaturezaDoTitulo.Pagar, joao)).Conta.Should().Be("Banco · segunda conta");
        a.Relogio.Hora = new TimeOnly(11, 0);
        var primeira = await a.Banco().Set<ContaFinanceira>().Where(c => c.Nome == "Banco · conta movimento").Select(c => c.Id).SingleAsync();
        (await contas.PagarAsync(parcelas[1].ParcelaId, Guid.NewGuid(), primeira)).Sucesso.Should().BeTrue();
        (await contas.SugerirAsync(NaturezaDoTitulo.Pagar, joao)).Conta.Should().Be("Banco · conta movimento", "o último pagamento decide");
        (await contas.SugerirAsync(NaturezaDoTitulo.Pagar, outro)).Conta.Should().Be("Banco · conta movimento", "quem nunca pagou recebe a conta padrão");
    }

    [FatoComBanco]
    public async Task Contas_simples_abas_pagar_em_um_clique_desfazer_e_conta_nova_enxuta()
    {
        await using var a = await AmbienteAsync();
        var contas = a.Servico<IServicoDasContasSimples>();
        var fornecedor = await a.ContraparteAsync("Fornecedor Exemplo Contas", TipoDeContraparte.Fornecedor);
        var sugestao = await contas.SugerirAsync(NaturezaDoTitulo.Pagar, fornecedor);
        (sugestao.Categoria, sugestao.Conta).Should().Be(("8.99 Outras despesas", "Banco · conta movimento"));

        (await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Pagar, Guid.Empty, 10m, Hoje))).Campo.Should().Be("quem");
        (await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Pagar, fornecedor, 0m, Hoje))).Campo.Should().Be("valor");
        (await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Pagar, fornecedor, 10m, Hoje, Parcelas: 0))).Campo.Should().Be("parcelas");
        var aVencer = await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Pagar, fornecedor, 300m, Hoje.AddDays(5), Parcelas: 3));
        aVencer.Sucesso.Should().BeTrue(aVencer.Mensagem);
        var vencida = await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Pagar, fornecedor, 80m, Hoje.AddDays(-3), Descricao: "Conta de luz"));
        vencida.Sucesso.Should().BeTrue(vencida.Mensagem);

        var lista = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar));
        lista.Abas.Should().Equal(new TotalDaAba(AbaDasContas.AVencer, 3, 300m), new TotalDaAba(AbaDasContas.Vencidas, 1, 80m), new TotalDaAba(AbaDasContas.Pagas, 0, 0m));
        lista.Linhas.Select(l => (l.Parcela, l.Parcelas, l.Valor)).Should().Equal((1, 3, 100m), (2, 3, 100m), (3, 3, 100m));
        lista.Linhas[0].Should().Match<ContaNaLista>(l => l.Quem == "Fornecedor Exemplo Contas" && l.Categoria == "8.99 Outras despesas" && l.ContaSugerida == "Banco · conta movimento");
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar, AbaDasContas.Vencidas, Busca: "luz"))).Linhas.Should().ContainSingle();
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar, AbaDasContas.Vencidas, Busca: "nada disso"))).Linhas.Should().BeEmpty();

        // 1 clique: paga o saldo com a conta sugerida; o duplo clique devolve o mesmo movimento.
        var parcela = (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar, AbaDasContas.Vencidas))).Linhas.Single();
        var chave = Guid.NewGuid();
        var pago = await contas.PagarAsync(parcela.ParcelaId, chave);
        pago.Sucesso.Should().BeTrue(pago.Mensagem);
        (await contas.PagarAsync(parcela.ParcelaId, chave)).Valor.Should().Be(pago.Valor, "duplo clique");
        var pagas = await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar, AbaDasContas.Pagas));
        pagas.Linhas.Single().Should().Match<ContaNaLista>(l => l.PagaEm == Hoje && l.MovimentoId == pago.Valor && l.PodeDesfazer);
        pagas.Abas.Single(x => x.Aba == AbaDasContas.Pagas).Should().Be(new TotalDaAba(AbaDasContas.Pagas, 1, 80m));

        // Outra pessoa não desfaz; quem pagou desfaz e a conta volta para Vencidas.
        a.Usuario.Entrar("Outra Pessoa do Financeiro", UsuarioFalso.TodasAsPermissoes);
        (await contas.DesfazerAsync(pago.Valor)).Mensagem.Should().Contain("Estornar");
        a.Usuario.Entrar("Renata Gestora", UsuarioFalso.TodasAsPermissoes, RenataId);
        var desfeito = await contas.DesfazerAsync(pago.Valor);
        desfeito.Sucesso.Should().BeTrue(desfeito.Mensagem);
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar))).Abas.Single(x => x.Aba == AbaDasContas.Vencidas).Quantidade.Should().Be(1);
        (await a.Banco().Set<Movimento>().CountAsync(m => m.EstornoDeId == pago.Valor && m.MotivoDoEstorno == ServicoDasContasSimples.MotivoDoDesfazer)).Should().Be(1);
        (await contas.DesfazerAsync(pago.Valor)).Sucesso.Should().BeFalse("já desfeito");

        // Quando passa do prazo, o Desfazer manda usar o Estornar.
        var outro = await contas.PagarAsync(parcela.ParcelaId, Guid.NewGuid());
        outro.Sucesso.Should().BeTrue(outro.Mensagem);
        a.Relogio.Hoje = Hoje.AddDays(1); // o relógio de teste anda de dia em dia: bem mais que os 15 minutos
        (await contas.DesfazerAsync(outro.Valor)).Mensagem.Should().Contain("Estornar");
    }
}
