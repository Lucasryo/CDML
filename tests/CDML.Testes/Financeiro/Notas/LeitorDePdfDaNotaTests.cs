using CDML.Aplicacao.Financeiro.Notas;
using FluentAssertions;
using static CDML.Testes.Financeiro.Notas.NotasDeExemplo;
using static CDML.Testes.Financeiro.Notas.PdfsDeExemplo;

namespace CDML.Testes.Financeiro.Notas;

/// <summary>Rodada v86: o texto do PDF da nota (DANFSe e DANFE fictícios, gerados aqui), o escaneado, o corrompido e as provas negativas.</summary>
public class LeitorDePdfDaNotaTests
{
    private static readonly string Cpf = Recepcao.RecepcaoNoBancoTests.Cpf("518237469");

    [Fact]
    public void DANFSe_nacional_da_os_campos_pelo_rotulo_e_a_chave_manda_no_cnpj_e_no_numero()
    {
        var lido = LeitorDePdfDaNota.Ler(DANFSe(Clinica, "Clínica Exemplo", Cpf, "Paciente Exemplo PDF", 77, 350m, 340m));

        lido.Should().BeEquivalentTo(new
        {
            TemTexto = true,
            Tipo = (TipoDeNota?)TipoDeNota.NFSe,
            Chave = ChaveNFSe(Clinica, 77),
            Numero = "77",
            Emissao = (DateOnly?)new DateOnly(2026, 11, 12),
            Vencimento = (DateOnly?)null,
            ValorLiquido = (decimal?)340m,
            ValorBruto = (decimal?)350m,
            EmitenteDocumento = Clinica,
            EmitenteNome = "Clinica Exemplo",
            DestinatarioDocumento = Cpf,
            DestinatarioNome = "Paciente Exemplo PDF",
        });
        lido.Valor.Should().Be(340m, "o valor da conta é o líquido");
    }

    [Fact]
    public void DANFSe_sem_chave_acha_o_numero_pelo_rotulo_e_a_duplicidade_vira_numero_mais_cnpj()
    {
        var lido = LeitorDePdfDaNota.Ler(DANFSe(Laboratorio, "Laboratório Exemplo de Análises", Clinica, "Clínica Exemplo", 55, 200m, 200m, comChave: false));

        (lido.Chave, lido.Numero, lido.EmitenteDocumento, lido.DestinatarioDocumento).Should().Be((null, "55", Laboratorio, Clinica));
        lido.ChaveDeDuplicidade.Should().Be($"nfse:{Laboratorio}:55", "o mesmo formato da NFS-e ABRASF: a mesma nota pelo XML não entra de novo");
    }

    [Fact]
    public void DANFE_da_o_emitente_sem_rotulo_a_chave_em_grupos_o_total_e_o_vencimento()
    {
        var lido = LeitorDePdfDaNota.Ler(DANFE(Fornecedor, "Distribuidora Exemplo de Materiais Ltda", Clinica, 123, 1234.56m));

        lido.Should().BeEquivalentTo(new
        {
            TemTexto = true,
            Tipo = (TipoDeNota?)TipoDeNota.NFe,
            Chave = ChaveNFeValida(Fornecedor, 123),
            Numero = "123",
            Serie = "1",
            Emissao = (DateOnly?)new DateOnly(2026, 11, 10),
            Vencimento = (DateOnly?)new DateOnly(2026, 12, 10),
            ValorLiquido = (decimal?)null,
            ValorBruto = (decimal?)1234.56m,
            EmitenteDocumento = Fornecedor,
            EmitenteNome = "Distribuidora Exemplo de Materiais Ltda",
            DestinatarioDocumento = Clinica,
            DestinatarioNome = "Clinica Exemplo",
        });
    }

    [Fact]
    public void Escaneado_e_corrompido_viram_sem_texto_e_nunca_lancam()
    {
        LeitorDePdfDaNota.Ler(Escaneado()).Should().Be(NotaDoPdf.SemTexto);
        LeitorDePdfDaNota.Ler(Corrompido()).Should().Be(NotaDoPdf.SemTexto);
        LeitorDePdfDaNota.Ler([]).Should().Be(NotaDoPdf.SemTexto);
        LeitorDePdfDaNota.Ler(new byte[LeitorDeNotaFiscal.PdfMaximo + 1]).Should().Be(NotaDoPdf.SemTexto, "passou do limite: nem abre");
        LeitorDePdfDaNota.PareceUmPdf(Corrompido()).Should().BeTrue();
        LeitorDePdfDaNota.PareceUmPdf(Zip(("a.xml", Bytes("<a/>")))).Should().BeFalse();
    }

    [Fact]
    public void Prova_negativa_nada_e_inventado()
    {
        // Um PDF com texto que não é nota: dinheiro, data e números soltos não viram campo (só valem com o rótulo).
        var cardapio = LeitorDePdfDaNota.Ler(Pagina((40, 800, "Cardápio da semana", 14), (40, 780, "Prato do dia 12,50", 10), (40, 760, "Atualizado em 20/11/2026", 10),
            (40, 740, "Pedido 4455566600019912345678901234567890123456", 10)));
        cardapio.Should().BeEquivalentTo(new { TemTexto = true, Tipo = (TipoDeNota?)null, Chave = (string?)null, Numero = (string?)null, Emissao = (DateOnly?)null,
            Valor = (decimal?)null, EmitenteDocumento = (string?)null, DestinatarioDocumento = (string?)null });

        // CNPJ com o dígito errado não é lido; a chave de 44 com o dígito errado também não (o número não sai dela).
        var errado = Clinica[..12] + (Clinica[12] == '9' ? "0" : ((char)(Clinica[12] + 1)).ToString()) + Clinica[13];
        var certa = ChaveNFeValida(Fornecedor, 9);
        var chaveErrada = certa[..43] + (certa[43] == '9' ? "0" : ((char)(certa[43] + 1)).ToString());
        var lido = LeitorDePdfDaNota.Ler(DANFE(Fornecedor, "Distribuidora Exemplo", errado, 9, 50m, vencimento: null, chave: chaveErrada));
        lido.Chave.Should().BeNull();
        lido.DestinatarioDocumento.Should().BeNull("o CNPJ do destinatário tem o dígito errado");
        lido.EmitenteDocumento.Should().Be(Fornecedor, "sem chave, vale o CNPJ rotulado do emitente");
        lido.Numero.Should().Be("9", "sem chave, vale o \"Nº\" do DANFE");
        lido.Vencimento.Should().BeNull("o DANFE não tem fatura: não se inventa vencimento");
    }
}
