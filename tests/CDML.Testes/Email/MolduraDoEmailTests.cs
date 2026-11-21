using AngleSharp.Html.Parser;
using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Cobranca.Portas;
using CDML.Aplicacao.Email;
using CDML.Aplicacao.Portal;
using CDML.Integracoes.Email;
using FluentAssertions;

namespace CDML.Testes.Email;

/// <summary>
/// A moldura única de e-mail, v2 (dono, 21/11/2026: "profissional, como o Nubank") e os quatro e-mails que passam por ela.
/// Dados fictícios; nenhum envio.
/// </summary>
public class MolduraDoEmailTests
{
    private const string Raiz = "https://cdml.clinica.exemplo";
    private static readonly RodapeDoEmail Rodape = new("Clínica Exemplo", "(21) 0000-0000", "Rua Fictícia, 100 · Cidade Exemplo", Raiz);

    private static EmailNaMoldura Exemplo(string paragrafo = "Olá, Ana. Seu acesso foi criado.") =>
        new("Seu acesso ao portal", [paragrafo], [new LinhaDeDestaque("Usuário", "ana.souza"), new LinhaDeDestaque("Senha provisória", "Xk7#pQ2m", true)],
            new BotaoDoEmail("Entrar no portal", Raiz + "/portal/entrar"), ["Não reconhece? Avise a recepção."],
            TipoDeEmail.Acesso, "Seu usuário e a senha provisória.", AvisoDeSeguranca: true);

    [Fact]
    public void Html_de_email_valido_com_a_marca_do_proprio_dominio_e_o_texto_puro_junto()
    {
        var c = MolduraDoEmail.Montar(Exemplo(), Rodape);
        var doc = new HtmlParser().ParseDocument(c.Html);
        doc.QuerySelectorAll("script, link[rel=stylesheet], iframe, form").Should().BeEmpty("e-mail não leva script nem recurso de fora");
        doc.QuerySelector("table[width='600']").Should().NotBeNull("largura 600");
        var imagens = doc.QuerySelectorAll("img").ToList();
        imagens.Should().NotBeEmpty().And.OnlyContain(i => i.GetAttribute("src")!.StartsWith(Raiz + "/email/", StringComparison.Ordinal),
            "logo e ícone só do próprio domínio, sem parâmetro por destinatário");
        imagens.Should().OnlyContain(i => !i.GetAttribute("src")!.Contains('?', StringComparison.Ordinal));
        var logo = imagens.First(i => i.GetAttribute("src")!.EndsWith("logo-branca.png", StringComparison.Ordinal));
        logo.GetAttribute("alt").Should().Be("Clínica Exemplo");
        logo.GetAttribute("width").Should().Be("170");
        logo.GetAttribute("height").Should().Be("32");
        imagens.Should().Contain(i => i.GetAttribute("src")!.EndsWith("icone-acesso.png", StringComparison.Ordinal), "ícone por tipo");
        c.Html.Should().NotContain("#162D4A", "azul-marinho só dentro do PNG do logo").And.NotContain("gradient").And.NotContain("http://fonts");
        c.Texto.Should().StartWith("Seu acesso ao portal").And.Contain("Usuário: ana.souza").And.Contain("Entrar no portal: " + Raiz + "/portal/entrar")
            .And.Contain(MolduraDoEmail.AvisoDeSeguranca).And.Contain(MolduraDoEmail.AvisoAutomatico).And.NotContain("<");
    }

    [Fact]
    public void Precabecalho_cartao_com_campos_e_botao_de_48()
    {
        var c = MolduraDoEmail.Montar(Exemplo(), Rodape);
        c.Html.Should().Contain("Seu usuário e a senha provisória.", "o pré-cabeçalho aparece na caixa de entrada");
        c.Html.Should().Contain("class=\"cdml-cartao\"").And.Contain("class=\"cdml-campo\"");
        c.Html.Should().Contain("padding:14px 32px").And.Contain("line-height:20px;font-weight:700;color:#FFFFFF", "14 + 20 + 14 = 48");
        c.Html.Should().Contain("class=\"cdml-seguranca\"");
    }

    [Fact]
    public void Sem_endereco_publico_a_marca_vai_em_texto_e_nada_de_imagem()
    {
        var c = MolduraDoEmail.Montar(Exemplo(), new RodapeDoEmail("Clínica Exemplo", null));
        new HtmlParser().ParseDocument(c.Html).QuerySelectorAll("img").Should().BeEmpty();
        c.Html.Should().Contain(">Clínica Exemplo</p>");
    }

    [Fact]
    public void Conteudo_de_gente_e_escapado_contra_injecao_de_html()
    {
        var c = MolduraDoEmail.Montar(Exemplo("<script>alert(1)</script><b>oi</b>"), new RodapeDoEmail("<img src=x onerror=1>", null, null, Raiz));
        c.Html.Should().NotContain("<script>alert").And.NotContain("<b>oi</b>").And.NotContain("<img src=x");
        c.Html.Should().Contain("&lt;script&gt;");
        var js = MolduraDoEmail.Montar(Exemplo() with { Botao = new BotaoDoEmail("Abrir", "javascript:alert(1)") }, Rodape);
        js.Html.Should().NotContain("href=\"javascript", "só http(s) completo vira link").And.NotContain("class=\"cdml-botao\"");
        MolduraDoEmail.Imagem(new RodapeDoEmail(null, null, null, "javascript:alert(1)"), "logo-branca.png").Should().BeNull();
    }

    [Fact]
    public void Rodape_sem_linha_vazia_quando_falta_clinica_endereco_ou_telefone()
    {
        MolduraDoEmail.LinhasDoRodape(Rodape).Should().Equal("Clínica Exemplo", "Rua Fictícia, 100 · Cidade Exemplo", "Para falar com a clínica: (21) 0000-0000", MolduraDoEmail.AvisoAutomatico);
        MolduraDoEmail.LinhasDoRodape(new RodapeDoEmail("  ", null)).Should().Equal(MolduraDoEmail.AvisoAutomatico);
        var c = MolduraDoEmail.Montar(Exemplo(), RodapeDoEmail.Vazio);
        c.Html.Should().NotContain("<br><br>").And.NotContain("Para falar com a clínica");
        c.Texto.Should().NotContain("\n\n\n");
    }

    [Fact]
    public void Acesso_do_portal_com_usuario_e_senha_em_campos_e_o_aviso_de_seguranca()
    {
        var m = ServicoDeAcessoDoPaciente.MensagemDoAcesso("Clínica Exemplo", "Ana Fictícia Souza", "ana@exemplo.com.br", "ana.souza", "Xk7#pQ2m", "chave-1", Rodape);
        m.Assunto.Should().Be("Seu acesso ao portal do paciente · Clínica Exemplo");
        m.CorpoHtml.Should().Contain("class=\"cdml-campo\"").And.Contain("ana.souza").And.Contain("Xk7#pQ2m").And.Contain(Raiz + "/portal/entrar")
            .And.Contain(MolduraDoEmail.AvisoDeSeguranca).And.Contain("icone-acesso.png");
        m.CorpoTexto.Should().Contain("Usuário: ana.souza").And.Contain("Senha provisória: Xk7#pQ2m").And.Contain("Olá, Ana.");
    }

    [Fact]
    public void Redefinicao_de_senha_com_o_botao_o_logo_do_mesmo_dominio_e_o_aviso()
    {
        var m = ServicoDeEntrada.MensagemDeRedefinicao("Renata Gestora", "renata@exemplo.com.br", Raiz + "/entrar/redefinir/abc", "redefinicao-1");
        m.Assunto.Should().Be("Redefinir a senha do CDML");
        m.CorpoHtml.Should().Contain("class=\"cdml-botao\"").And.Contain("Criar senha nova").And.Contain(Raiz + "/email/icone-senha.png")
            .And.Contain(MolduraDoEmail.AvisoDeSeguranca);
        m.CorpoTexto.Should().Contain("Criar senha nova: " + Raiz + "/entrar/redefinir/abc").And.Contain("30 minutos");
    }

    [Fact]
    public void Regua_valor_grande_pix_em_caixa_propria_e_o_texto_do_modelo()
    {
        var clinica = new DadosDaClinicaParaCobranca("Clínica Exemplo", "(21) 0000-0000", "Clínica Exemplo Ltda", null, "Rua Fictícia, 100", null, null, null);
        const string pix = "00020126580014BR.GOV.BCB.PIX0136chave-ficticia-000052040000530398654061500.005802BR5915CLINICA EXEMPLO6009CIDADE62070503***6304ABCD";
        var m = ExecutorDaRegua.MensagemNaMoldura("ana@exemplo.com.br", "Lembrete de pagamento",
            $"<p style=\"margin:0 0 16px 0\">Olá, Ana. Sua parcela vence amanhã.</p><p style=\"margin:0 0 16px 0\">PIX copia e cola:<br>{pix}</p>",
            $"Olá, Ana. Sua parcela vence amanhã.\n\nPIX copia e cola:\n{pix}", "regua-1", clinica, new ValorEmDestaque(150m, "Vence em 25/11/2026"), Raiz);
        m.CorpoHtml.Should().Contain("R$ 150,00").And.Contain("Vence em 25/11/2026").And.Contain("class=\"cdml-pix\"").And.Contain(pix)
            .And.Contain("Olá, Ana. Sua parcela vence amanhã.").And.Contain("icone-cobranca.png").And.Contain("Rua Fictícia, 100");
        m.CorpoHtml.Should().Contain("R$ 150,00 · Vence em 25/11/2026", "o pré-cabeçalho diz o valor e o vencimento");
        System.Text.RegularExpressions.Regex.Matches(m.CorpoHtml, "PIX copia e cola", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Count.Should().Be(1, "o rótulo do modelo entra na caixa: não aparece duas vezes");
        m.CorpoTexto.Should().StartWith("Lembrete de pagamento").And.Contain("Valor: R$ 150,00").And.Contain(pix).And.Contain(MolduraDoEmail.AvisoAutomatico);
    }

    [Fact]
    public void Email_de_teste_na_moldura()
    {
        var c = VerificacaoDoEmail.CorpoDoTeste("Renata Gestora", "21/11/2026 às 10:00");
        c.Html.Should().Contain("O e-mail está funcionando").And.Contain("Renata Gestora").And.Contain(MolduraDoEmail.AvisoAutomatico);
        c.Texto.Should().Contain("pedido por Renata Gestora em 21/11/2026 às 10:00");

        // Com o endereço público, o teste mostra o logo da clínica, do próprio domínio, como os outros e-mails.
        var comLogo = VerificacaoDoEmail.CorpoDoTeste("Renata Gestora", "21/11/2026 às 10:00", "https://sistema.clinica.exemplo");
        comLogo.Html.Should().Contain("https://sistema.clinica.exemplo/email/");
    }
}
