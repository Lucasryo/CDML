using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Acesso;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio.v8;

/// <summary>
/// v107 (dono, 03/12/2026: o médico do ultrassom não quer digitar tudo): o laudo nasce com o NOME do modelo como título
/// ("Ultrassonografia da tireoide"), o médico troca se quiser, e sem modelo o título é "Laudo"; o texto do modelo guarda as quebras de
/// linha e os espaços das lacunas. A assinatura digitalizada: o Master envia, troca e remove no cadastro do profissional, com trilha;
/// só PNG ou JPG de verdade, até 1 MB; a folha a lê pelo profissional que assina. Dados fictícios.
/// </summary>
public partial class DocumentosNoBancoTests
{
    private const string TextoDoUltrassom = "TIREOIDE:\nLobo direito: x  x  mm\nLobo esquerdo: ___\n\nIMPRESSÃO: exame dentro da normalidade.";

    private static void MasterDosModelos(Cenario c) =>
        c.A.Usuario.Entrar("Master Exemplo", [.. DoProfissional, PermissoesDoConsultorio.VerTodos, PermissoesDoConsultorio.ModelosDaClinica], IdDoMaster);

    private static void MasterDosAcessos(Cenario c) => c.A.Usuario.Entrar("Master Exemplo", [PermissoesDoAcesso.Gerenciar], IdDoMaster);

    private static AssinaturaDoProfissional Assinaturas(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Arquivos);

    /// <summary>Um PNG mínimo de verdade (assinatura do PNG + o resto em branco), fictício.</summary>
    private static byte[] Png(int tamanho = 64)
    {
        var b = new byte[tamanho];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(b, 0);
        return b;
    }

    [FatoComBanco]
    public async Task V107_o_laudo_nasce_com_o_nome_do_modelo_como_titulo_e_guarda_as_lacunas_do_texto()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        MasterDosModelos(c);
        var modelo = await Atos(a).SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Laudo, "Ultrassonografia da tireoide", TextoDoUltrassom, DaClinica: true));
        modelo.Sucesso.Should().BeTrue(modelo.Mensagem);

        var id = await AtendimentoAsync(c, 14);
        var laudo = await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, ModeloId: modelo.Valor));
        laudo.Sucesso.Should().BeTrue(laudo.Mensagem);
        laudo.Valor!.Titulo.Should().Be("Ultrassonografia da tireoide", "o nome do modelo é o título da folha");
        laudo.Valor.Texto.Should().Be(TextoDoUltrassom, "as quebras de linha e os espaços das lacunas (\"x  x  mm\") ficam");
        laudo.Valor.ProfissionalId.Should().Be(c.Profissional, "a folha procura a assinatura digitalizada de quem assina");

        var trocado = await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Titulo: "Ultrassonografia da tireoide com Doppler",
            Texto: "Texto ajustado.", ModeloId: modelo.Valor));
        trocado.Valor!.Titulo.Should().Be("Ultrassonografia da tireoide com Doppler", "o título do modelo é editável");

        var semModelo = await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Laudo livre."));
        semModelo.Valor!.Titulo.Should().Be("Laudo", "sem modelo, o título padrão é \"Laudo\"");

        var relido = (await Leituras(a).DocumentoAsync(laudo.Valor.Id))!;
        (relido.Titulo, relido.Texto, relido.ProfissionalId).Should().Be((laudo.Valor.Titulo, TextoDoUltrassom, c.Profissional), "a reimpressão é a mesma folha");
    }

    [FatoComBanco]
    public async Task V107_o_Master_envia_troca_e_remove_a_assinatura_digitalizada_com_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await Assinaturas(a).ImagemAsync(c.Profissional)).Should().BeNull("sem imagem, a folha sai só com a linha");

        Dra(c);
        (await Assinaturas(a).EnviarAsync(c.Profissional, new MemoryStream(Png()), "assinatura.png")).Sucesso.Should().BeFalse("só o Master envia a assinatura");

        MasterDosAcessos(c);
        var gif = new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0, 0 };
        var recusado = await Assinaturas(a).EnviarAsync(c.Profissional, new MemoryStream(gif), "assinatura.png");
        (recusado.Sucesso, recusado.Campo).Should().Be((false, "assinatura"), "o tipo vem dos bytes, não do nome do arquivo");
        (await Assinaturas(a).EnviarAsync(c.Profissional, new MemoryStream(Png((int)ImagemDaAssinatura.TamanhoMaximo + 1)), "grande.png")).Mensagem
            .Should().Contain("1 MB");

        var enviado = await Assinaturas(a).EnviarAsync(c.Profissional, new MemoryStream(Png()), "assinatura.png");
        enviado.Sucesso.Should().BeTrue(enviado.Mensagem);
        var imagem = (await Assinaturas(a).ImagemAsync(c.Profissional))!;
        imagem.Tipo.Should().Be("image/png");
        imagem.DataUrl.Should().StartWith("data:image/png;base64,iVBORw0KGgo", "a folha leva a imagem dentro da página, sem endereço");
        (await Assinaturas(a).ImagemAsync(c.Outro)).Should().BeNull("a assinatura é de um profissional só");

        var jpg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, 0x4A, 0x46 };
        (await Assinaturas(a).EnviarAsync(c.Profissional, new MemoryStream(jpg), "nova.jpg")).Sucesso.Should().BeTrue();
        (await Assinaturas(a).ImagemAsync(c.Profissional))!.Tipo.Should().Be("image/jpeg", "trocar envia outra imagem");

        (await Assinaturas(a).RemoverAsync(c.Profissional)).Sucesso.Should().BeTrue();
        (await Assinaturas(a).ImagemAsync(c.Profissional)).Should().BeNull("removida, a folha volta a sair só com a linha");
        (await Assinaturas(a).RemoverAsync(c.Profissional)).Campo.Should().Be("assinatura", "não há o que remover");

        var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.Acao == "profissional.assinatura").OrderBy(r => r.Id).Select(r => r.Resumo).ToListAsync();
        trilha.Should().HaveCount(3);
        trilha[0].Should().StartWith("Assinatura digitalizada de Dra. Ana Exemplo enviada (PNG");
        trilha[1].Should().StartWith("Assinatura digitalizada de Dra. Ana Exemplo trocada (JPG");
        trilha[2].Should().Be("Assinatura digitalizada de Dra. Ana Exemplo removida");
        (await a.Banco().Set<ProfissionalDaClinica>().SingleAsync(p => p.Id == c.Profissional)).AssinaturaArquivo.Should().BeNull();
    }
}
