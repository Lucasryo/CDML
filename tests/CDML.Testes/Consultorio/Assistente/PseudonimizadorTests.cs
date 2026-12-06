using CDML.Aplicacao.Consultorio.Assistente;
using FluentAssertions;

namespace CDML.Testes.Consultorio.Assistente;

/// <summary>
/// v115, a minimização de dados do assistente da consulta: o texto que sai do servidor não leva nome, CPF, telefone, e-mail, endereço,
/// data de nascimento nem número de documento ou carteira; a resposta volta com os valores no lugar dos marcadores. Só dados fictícios.
/// </summary>
public class PseudonimizadorTests
{
    private static readonly IdentificadoresDoPaciente Ficha = new(
        ["Maria Aparecida Souza Teste", "Cida"],
        ["123.456.789-09"],
        ["(11) 98765-4321"],
        ["maria.teste@exemplo.com"],
        ["Rua das Acácias Fictícias, 100, Bairro Inventado"],
        new DateOnly(1980, 3, 15));

    private static Pseudonimizador Novo() => new(Ficha.ComNomes("Dra. Ana Exemplo"));

    [Theory]
    [InlineData("Maria Aparecida Souza Teste refere dor lombar.", "Maria Aparecida Souza Teste")]
    [InlineData("MARIA APARECIDA SOUZA TESTE refere dor lombar.", "MARIA APARECIDA")]
    [InlineData("maria aparecida souza teste refere dor.", "maria")]
    [InlineData("Dona Maria chegou com a filha.", "Maria")]
    [InlineData("Sra. Souza relata insônia.", "Souza")]
    [InlineData("Cida (nome social) relata cansaço.", "Cida")]
    [InlineData("Paciente atendida pela Dra. Ana Exemplo.", "Exemplo")]
    [InlineData("CPF 123.456.789-09 conferido.", "123.456.789-09")]
    [InlineData("CPF 12345678909 conferido.", "12345678909")]
    [InlineData("Documento 123 456 789 09.", "123 456 789")]
    [InlineData("Ligar para (11) 98765-4321 se piorar.", "98765-4321")]
    [InlineData("Contato 11987654321.", "11987654321")]
    [InlineData("Contato +55 11 98765 4321.", "98765 4321")]
    [InlineData("Outro telefone (21) 3333-4444.", "3333-4444")]
    [InlineData("E-mail maria.teste@exemplo.com para o resultado.", "maria.teste@exemplo.com")]
    [InlineData("E-mail MARIA.TESTE@EXEMPLO.COM.", "EXEMPLO.COM")]
    [InlineData("Outro e-mail: fulano_ficticio@dominio.org.", "fulano_ficticio@dominio.org")]
    [InlineData("Mora na Rua das Acácias Fictícias, 100, Bairro Inventado.", "Acácias")]
    [InlineData("Mora na rua das acacias ficticias, perto do posto.", "acacias")]
    [InlineData("Nascida em 15/03/1980.", "15/03/1980")]
    [InlineData("DN 1980-03-15.", "1980-03-15")]
    [InlineData("CEP 01234-567.", "01234-567")]
    [InlineData("Carteira do convênio 0012345678901.", "0012345678901")]
    [InlineData("Cartão SUS 898001234567890.", "898001234567890")]
    [InlineData("RG 12345678.", "12345678")]
    [InlineData("CNPJ do empregador 12.345.678/0001-90.", "12.345.678/0001-90")]
    [InlineData("RG 12.345.678-9 apresentado.", "12.345.678-9")]
    [InlineData("RG 1.234.567-X apresentado.", "1.234.567-X")]
    [InlineData("RG 12.345.6789.", "12.345.678")]
    [InlineData("CPF do pai 987 654 321 00.", "987 654 321")]
    [InlineData("CEP 12.345-678.", "12.345-678")]
    [InlineData("Nascida em 15 de março de 1980.", "15 de março de 1980")]
    [InlineData("DN 15 de marco de 1980.", "marco de 1980")]
    [InlineData("DN 15/mar/1980.", "15/mar/1980")]
    [InlineData("DN 15 Mar 80.", "15 Mar 80")]
    public void O_que_identifica_vira_marcador_e_nada_dele_sobra_no_texto_que_sai(string texto, string identificador)
    {
        var p = Novo();
        var saida = p.Pseudonimizar(texto);

        saida.Should().NotContain(identificador);
        saida.Should().MatchRegex(@"\[(NOME|CPF|TELEFONE|EMAIL|ENDERECO|DOCUMENTO|CEP|NASCIMENTO)_\d+\]");
        p.RestaIdentificador(saida).Should().BeFalse("a segunda trava aprova o texto já mascarado");
        p.Reidratar(saida).Should().Be(texto, "a resposta volta com os valores no lugar dos marcadores");
    }

    [Theory]
    [InlineData("PA 120x80 mmHg, FC 72 bpm, Tax 36,8 °C, Sat 98%.")]
    [InlineData("Amoxicilina 500 mg de 8/8 h por 7 dias.")]
    [InlineData("Glicemia 98 mg/dL; HbA1c 6,1%. Retorno em 30 dias.")]
    [InlineData("DUM 02/10/2026. Dor há 3 dias, piora ao deitar.")]
    [InlineData("Anamnese: nega alergias. Mariana Trench não é nome aqui.")]
    public void O_texto_clinico_sem_identificador_sai_como_veio(string texto)
    {
        var p = Novo();
        p.Pseudonimizar(texto).Should().Be(texto);
        p.Marcadores.Should().Be(0);
    }

    [Fact]
    public void O_mesmo_valor_recebe_o_mesmo_marcador_e_valores_diferentes_marcadores_diferentes()
    {
        var p = Novo();
        var saida = p.Pseudonimizar("Maria liga do 11987654321. Depois Maria ligou do (21) 3333-4444.");
        saida.Should().Be("[NOME_1] liga do [TELEFONE_1]. Depois [NOME_1] ligou do [TELEFONE_2].");
        p.Marcadores.Should().Be(3);
    }

    [Fact]
    public void O_nome_inteiro_vira_um_marcador_so_e_a_parte_conectiva_nao_e_mascarada()
    {
        var p = Novo();
        p.Pseudonimizar("Maria Aparecida Souza Teste, de 45 anos, da zona norte.")
            .Should().Be("[NOME_1], de 45 anos, da zona norte.");
    }

    [Fact]
    public void Nome_dentro_de_outra_palavra_nao_e_mascarado()
    {
        var p = Novo();
        p.Pseudonimizar("Anamnese e anatomia normais; testes rápidos negativos.").Should().Be("Anamnese e anatomia normais; testes rápidos negativos.");
    }

    [Fact]
    public void Marcador_que_o_pedido_nao_criou_volta_como_veio()
    {
        var p = Novo();
        p.Pseudonimizar("Maria refere dor.");
        p.Reidratar("[NOME_1] refere dor; [NOME_9] e [CPF_3] não existem.").Should().Be("Maria refere dor; [NOME_9] e [CPF_3] não existem.");
    }

    [Fact]
    public void A_segunda_trava_acha_o_que_escapou()
    {
        var p = Novo();
        p.RestaIdentificador("Paciente Souza retorna.").Should().BeTrue("o sobrenome do cadastro");
        p.RestaIdentificador("Contato: alguem@exemplo.com").Should().BeTrue("um e-mail qualquer");
        p.RestaIdentificador("Documento 1234567").Should().BeTrue("número longo");
        p.RestaIdentificador("Telefone 9 8765 4321").Should().BeTrue("o telefone do cadastro com outra pontuação");
        p.RestaIdentificador("Nasceu em 15/03/1980.").Should().BeTrue("a data de nascimento do cadastro");
        p.RestaIdentificador("Nasceu em 15 de março de 1980.").Should().BeTrue("a data de nascimento por extenso");
        p.RestaIdentificador("RG 12.345.678-9").Should().BeTrue("RG com pontuação");
        p.RestaIdentificador("CEP 12.345-678").Should().BeTrue("CEP com ponto");
        p.RestaIdentificador("[NOME_1] retorna em 7 dias com PA 130x85.").Should().BeFalse();
        p.RestaIdentificador("Sintomas desde 15 de março de 2026.").Should().BeFalse("outra data é clínica");
    }

    [Fact]
    public void Sem_cadastro_os_padroes_gerais_ainda_mascaram()
    {
        var p = new Pseudonimizador(IdentificadoresDoPaciente.Nenhum);
        var saida = p.Pseudonimizar("CPF 98765432100, fone 11912345678, e-mail x.y@exemplo.com.");
        saida.Should().Be("CPF [CPF_1], fone [TELEFONE_1], e-mail [EMAIL_1].");
    }

    [Fact]
    public void A_carteirinha_do_convenio_conhecida_vira_marcador_com_qualquer_pontuacao()
    {
        var p = new Pseudonimizador(Ficha with { Documentos = [.. Ficha.Documentos, "0123456789012"] });
        var saida = p.Pseudonimizar("Carteira 0123.456.789.012 conferida.");
        saida.Should().NotContain("456.789").And.Contain("[DOCUMENTO_1]");
        p.RestaIdentificador("Carteira 0123 456 789 012").Should().BeTrue();
    }

    [Fact]
    public void Texto_vazio_e_emoji_nao_quebram()
    {
        var p = Novo();
        p.Pseudonimizar(null).Should().BeEmpty();
        p.Pseudonimizar("Maria 🙂 melhor.").Should().Be("[NOME_1] 🙂 melhor.");
        p.Reidratar(null).Should().BeEmpty();
    }
}
