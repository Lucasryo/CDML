using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>O termo de dados (LGPD) e os documentos administrativos do paciente: as regras do domínio e quem pode.</summary>
public class RegrasDoTermoEDosDocumentosTests
{
    private static readonly Autor Joana = new(Guid.NewGuid(), "Joana Matos");
    private static readonly DateTimeOffset Agora = new(2026, 11, 17, 9, 0, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Aceite_guarda_quem_e_quando_e_revogar_tambem_uma_vez_so()
    {
        var paciente = Guid.NewGuid();
        var t = TermoDeDadosDoPaciente.Aceitar(paciente, Joana, Agora);

        t.Should().Match<TermoDeDadosDoPaciente>(x => x.PacienteId == paciente && x.AceitoEm == Agora && x.AceitoPorNome == "Joana Matos" && x.AceitoPorId == Joana.Id && x.Vigente);
        t.VersaoDoTexto.Should().Be(TermoDeDadosDoPaciente.VersaoAtualDoTexto);

        t.Revogar(new Autor(null, "Sofia Lima"), Agora.AddDays(3));
        t.Vigente.Should().BeFalse();
        t.RevogadoPorNome.Should().Be("Sofia Lima");
        var deNovo = () => t.Revogar(Joana, Agora.AddDays(4));
        deNovo.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("termo");
        var semPaciente = () => TermoDeDadosDoPaciente.Aceitar(Guid.Empty, Joana, Agora);
        semPaciente.Should().Throw<RegraVioladaException>();
    }

    [Theory]
    [InlineData("rg.pdf", 1024, null)]
    [InlineData("pedido.JPG", 2048, null)]
    [InlineData("carteirinha.png", 2048, null)]
    [InlineData("exame.docx", 2048, "Formato não aceito. Anexe PDF, JPG ou PNG.")]
    [InlineData("rg.pdf", 0, "O arquivo está vazio. Digitalize de novo e anexe.")]
    [InlineData("rg.pdf", DocumentoAdministrativoDoPaciente.TamanhoMaximo + 1, "O arquivo passa de 10 MB. Digitalize em resolução menor ou salve como PDF e anexe de novo.")]
    public void Documento_aceita_so_pdf_jpg_e_png_de_ate_10_MB_e_a_recusa_diz_o_que_fazer(string nome, long tamanho, string? recusa) =>
        DocumentoAdministrativoDoPaciente.Recusa(nome, tamanho).Should().Be(recusa);

    [Fact]
    public void Documento_outro_pede_a_descricao_e_retirar_da_ficha_nao_apaga()
    {
        var paciente = Guid.NewGuid();
        var semDescricao = () => DocumentoAdministrativoDoPaciente.Anexar(paciente, TipoDeDocumentoAdministrativo.Outro, " ", "c", "x.pdf", "application/pdf", 10, "h", Joana, Agora);
        semDescricao.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("descricao");

        var d = DocumentoAdministrativoDoPaciente.Anexar(paciente, TipoDeDocumentoAdministrativo.Identidade, null, "chave", "rg.pdf", "application/pdf", 10, "h", Joana, Agora);
        d.Should().Match<DocumentoAdministrativoDoPaciente>(x => x.NaFicha && x.EnviadoPorNome == "Joana Matos" && x.ChaveDoArquivo == "chave");
        d.RetirarDaFicha(Joana, Agora.AddDays(1));
        d.NaFicha.Should().BeFalse();
        d.ChaveDoArquivo.Should().Be("chave", "retirar da ficha só esconde: o arquivo continua na porta de arquivos");
        var deNovo = () => d.RetirarDaFicha(Joana, Agora);
        deNovo.Should().Throw<RegraVioladaException>();
    }

    [Fact]
    public void So_a_recepcao_e_a_gerencia_recebem_o_termo_e_os_documentos_nunca_o_profissional()
    {
        var catalogo = new CatalogoDePermissoes(CatalogoDePermissoes.AssembliesDoSistema());
        foreach (var codigo in new[] { PermissoesDoTermoEDosDocumentos.TermoDeDados, PermissoesDoTermoEDosDocumentos.DocumentosDoPaciente })
        {
            catalogo.Codigos.Should().Contain(codigo);
            PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Recepcao, catalogo).Should().Contain(codigo);
            PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Gerente, catalogo).Should().Contain(codigo);
            PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Profissional, catalogo).Should().NotContain(codigo, "documento administrativo não é prontuário");
        }
    }
}
