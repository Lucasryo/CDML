using CDML.Aplicacao.Financeiro.Notas;
using CDML.Dominio.Financeiro;
using FluentAssertions;
using static CDML.Testes.Financeiro.Notas.NotasDeExemplo;

namespace CDML.Testes.Financeiro.Notas;

/// <summary>A leitura do XML e do zip (rodada v84), sem banco: NF-e, NFS-e nacional e ABRASF, e a segurança (XXE, bomba, caminho no zip).</summary>
public class LeitorDeNotaFiscalTests
{
    private static NotaLida Ler(string xml)
    {
        var doc = LeitorDeNotaFiscal.Carregar(Bytes(xml), out var motivo);
        doc.Should().NotBeNull(motivo);
        return LeitorDeNotaFiscal.Ler(doc!, out motivo) ?? throw new InvalidOperationException(motivo);
    }

    [Fact]
    public void Le_a_nfe_com_as_duplicatas_e_a_chave_de_44_digitos()
    {
        var n = Ler(NFe(Fornecedor, Clinica, 123, 300m, [("2026-12-10", 150m), ("2027-01-10", 150m)]));
        (n.Tipo, n.Chave, n.Numero, n.Serie, n.Emissao, n.Valor, n.EmitenteDocumento, n.DestinatarioDocumento, n.Cancelada).Should()
            .Be((TipoDeNota.NFe, ChaveNFe(Fornecedor, 123), "123", "1", new DateOnly(2026, 11, 10), 300m, Fornecedor, Clinica, false));
        n.Chave.Should().HaveLength(44);
        n.Duplicatas.Should().Equal(new DuplicataDaNota("001", new DateOnly(2026, 12, 10), 150m), new DuplicataDaNota("002", new DateOnly(2027, 1, 10), 150m));
        Ler(NFe(Fornecedor, Clinica, 124, 50m, cStat: "101")).Cancelada.Should().BeTrue("cStat 101 = cancelamento homologado");
    }

    [Fact]
    public void Le_a_nfse_nacional_e_a_abrasf()
    {
        var nacional = Ler(NFSeNacional(Clinica, "52998224725", "Paciente Exemplo Nota", 77, 350m));
        (nacional.Tipo, nacional.Numero, nacional.Valor, nacional.EmitenteDocumento, nacional.DestinatarioDocumento, nacional.DestinatarioNome)
            .Should().Be((TipoDeNota.NFSe, "77", 350m, Clinica, "52998224725", "Paciente Exemplo Nota"));
        nacional.Chave.Should().HaveLength(50);
        var abrasf = Ler(NFSeAbrasf(Laboratorio, Clinica, 55, 200m));
        (abrasf.Chave, abrasf.Valor, abrasf.EmitenteNome, abrasf.Emissao).Should().Be(($"nfse:{Laboratorio}:55", 200m, "Laboratório Exemplo de Análises", new DateOnly(2026, 11, 11)));
        Ler(NFSeAbrasf(Laboratorio, Clinica, 56, 200m, cancelada: true)).Cancelada.Should().BeTrue();
    }

    [Fact]
    public void Xml_com_dtd_ou_entidade_externa_e_recusado_sem_ler_nada()
    {
        const string Xxe = """<?xml version="1.0"?><!DOCTYPE x [<!ENTITY e SYSTEM "file:///etc/passwd">]><nfeProc><x>&e;</x></nfeProc>""";
        LeitorDeNotaFiscal.Carregar(Bytes(Xxe), out var motivo).Should().BeNull();
        motivo.Should().Contain("DTD");
        LeitorDeNotaFiscal.Carregar(Bytes("<nao-fecha>"), out motivo).Should().BeNull();
        motivo.Should().Be("Não é um XML bem formado.");
        var outro = LeitorDeNotaFiscal.Carregar(Bytes("<Recibo><Valor>10</Valor></Recibo>"), out _)!;
        LeitorDeNotaFiscal.Ler(outro, out motivo).Should().BeNull();
        motivo.Should().StartWith("Não é NF-e nem NFS-e");
    }

    [Fact]
    public void O_zip_abre_em_memoria_sem_usar_o_caminho_recusa_bomba_e_zip_dentro_de_zip()
    {
        var bomba = new byte[1_500_000]; // zeros: comprime mais de 100 vezes
        var zip = Zip(("../../fora/nota.xml", Bytes(NFe(Fornecedor, Clinica, 1, 10m))), ("pasta/danfe.pdf", Pdf("1")), ("bomba.xml", bomba), ("dentro.zip", Zip(("a.xml", Bytes("<a/>")))),
            ("leia.txt", Bytes("oi")));
        var (arquivos, recusados) = LeitorDeNotaFiscal.AbrirLote([new ArquivoEnviado("lote.zip", zip)]);
        arquivos.Select(a => a.Nome).Should().Equal("lote.zip › nota.xml", "lote.zip › danfe.pdf");
        arquivos.Should().OnlyContain(a => !a.Nome.Contains("..", StringComparison.Ordinal), "o caminho da entrada nunca é usado");
        recusados.Select(r => r.Arquivo).Should().BeEquivalentTo(["lote.zip › bomba.xml", "lote.zip › dentro.zip", "lote.zip › leia.txt"]);
        recusados.Single(r => r.Arquivo.EndsWith("bomba.xml", StringComparison.Ordinal)).Motivo.Should().Contain("bomba");
    }

    [Fact]
    public void O_lote_tem_limite_de_tamanho_e_de_arquivos()
    {
        var grande = new byte[LeitorDeNotaFiscal.XmlMaximo + 1];
        LeitorDeNotaFiscal.AbrirLote([new ArquivoEnviado("grande.xml", grande)]).Recusados.Single().Motivo.Should().Contain("passa de 2 MB");
        var muitos = Enumerable.Range(0, LeitorDeNotaFiscal.ArquivosNoLoteMaximo + 1).Select(i => new ArquivoEnviado($"n{i}.xml", Bytes("<a/>"))).ToList();
        var abrir = () => LeitorDeNotaFiscal.AbrirLote(muitos);
        abrir.Should().Throw<RegraVioladaException>().WithMessage("*200 arquivos*");
    }
}
