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
/// A moldura única de e-mail (pedido do dono, 21/11/2026) e os quatro e-mails que passam por ela. Dados fictícios; nenhum envio.
/// </summary>
public class MolduraDoEmailTests
{
    private static readonly RodapeDoEmail Rodape = new("Clínica Exemplo", "(21) 0000-0000");

    private static EmailNaMoldura Exemplo(string paragrafo = "Olá, Ana. Seu recibo está pronto.") =>
        new("Seu recibo", [paragrafo], [new LinhaDeDestaque("Valor", "R$ 150,00")],
            new BotaoDoEmail("Abrir o portal", "https://portal.clinica.exemplo/entrar"), ["Não reconhece? Avise a recepção."]);

    [Fact]
    public void Html_e_valido_de_email_e_o_texto_puro_vem_junto()
    {
        var c = MolduraDoEmail.Montar(Exemplo(), Rodape);
        var doc = new HtmlParser().ParseDocument(c.Html);
        doc.QuerySelectorAll("script, link[rel=stylesheet], iframe, form").Should().BeEmpty("e-mail não leva script nem recurso de fora");
        doc.QuerySelectorAll("img").Should().BeEmpty("o logo é texto: nenhuma imagem remota obrigatória");
        doc.QuerySelector("table[width='600']").Should().NotBeNull("largura 600");
        doc.Body!.TextContent.Should().Contain("Seu recibo").And.Contain("R$ 150,00").And.Contain(MolduraDoEmail.AvisoAutomatico);
        c.Html.Should().NotContain("@import").And.NotContain("http://fonts").And.NotContain("#162D4A", "azul-marinho só no logo");
        c.Texto.Should().Contain("Seu recibo").And.Contain("Valor: R$ 150,00").And.Contain("Abrir o portal: https://portal.clinica.exemplo/entrar")
            .And.Contain(MolduraDoEmail.AvisoAutomatico).And.NotContain("<");
    }

    [Fact]
    public void Botao_tem_48_de_altura_e_texto_de_16()
    {
        var c = MolduraDoEmail.Montar(Exemplo(), Rodape);
        c.Html.Should().Contain("padding:12px 24px").And.Contain("line-height:24px", "12 + 24 + 12 = 48");
        c.Html.Should().Contain("font-size:16px;line-height:24px");
    }

    [Fact]
    public void Conteudo_de_gente_e_escapado_contra_injecao_de_html()
    {
        var c = MolduraDoEmail.Montar(Exemplo("<script>alert(1)</script><b>oi</b>"), new RodapeDoEmail("<img src=x onerror=1>", null));
        c.Html.Should().NotContain("<script>alert").And.NotContain("<b>oi</b>").And.NotContain("<img src=x");
        c.Html.Should().Contain("&lt;script&gt;");
        var js = MolduraDoEmail.Montar(Exemplo() with { Botao = new BotaoDoEmail("Abrir", "javascript:alert(1)") }, Rodape);
        js.Html.Should().NotContain("href=\"javascript", "só http(s) completo vira link").And.NotContain("class=\"cdml-botao\"");
    }

    [Fact]
    public void Rodape_sem_linha_vazia_quando_falta_clinica_ou_telefone()
    {
        MolduraDoEmail.LinhasDoRodape(Rodape).Should().Equal("Clínica Exemplo", MolduraDoEmail.AvisoAutomatico, "Para falar com a clínica: (21) 0000-0000");
        MolduraDoEmail.LinhasDoRodape(new RodapeDoEmail("  ", null)).Should().Equal(MolduraDoEmail.AvisoAutomatico);
        var c = MolduraDoEmail.Montar(Exemplo(), RodapeDoEmail.Vazio);
        c.Html.Should().NotContain("<br><br>").And.NotContain("Para falar com a clínica");
        c.Texto.Should().NotContain("\n\n\n");
    }

    [Fact]
    public void Acesso_do_portal_na_moldura_com_usuario_e_senha_no_destaque()
    {
        var m = ServicoDeAcessoDoPaciente.MensagemDoAcesso("Clínica Exemplo", "Ana Fictícia Souza", "ana@exemplo.com.br", "ana.souza", "Xk7#pQ2m", "chave-1");
        m.Assunto.Should().Be("Seu acesso ao portal do paciente · Clínica Exemplo");
        m.CorpoHtml.Should().Contain("class=\"cdml-destaque\"").And.Contain("ana.souza").And.Contain("Xk7#pQ2m").And.Contain(MolduraDoEmail.AvisoAutomatico);
        m.CorpoTexto.Should().Contain("Usuário: ana.souza").And.Contain("Senha provisória: Xk7#pQ2m").And.Contain("Olá, Ana.");
    }

    [Fact]
    public void Redefinicao_de_senha_na_moldura_com_o_botao_e_o_endereco_escrito()
    {
        var m = ServicoDeEntrada.MensagemDeRedefinicao("Renata Gestora", "renata@exemplo.com.br", "https://cdml.clinica.exemplo/entrar/nova-senha?t=abc", "redefinicao-1");
        m.Assunto.Should().Be("Redefinir a senha do CDML");
        m.CorpoHtml.Should().Contain("class=\"cdml-botao\"").And.Contain("Criar senha nova").And.Contain("https://cdml.clinica.exemplo/entrar/nova-senha?t=abc");
        m.CorpoTexto.Should().Contain("Criar senha nova: https://cdml.clinica.exemplo/entrar/nova-senha?t=abc").And.Contain("30 minutos");
    }

    [Fact]
    public void Regua_embrulha_o_texto_do_modelo_com_o_rodape_da_clinica()
    {
        var clinica = new DadosDaClinicaParaCobranca("Clínica Exemplo", "(21) 0000-0000", "Clínica Exemplo Ltda", null, null, null, null, null);
        var m = ExecutorDaRegua.MensagemNaMoldura("ana@exemplo.com.br", "Lembrete da clínica", "<p>Olá, Ana. Sua parcela vence amanhã.</p>",
            "Olá, Ana. Sua parcela vence amanhã.", "regua-1", clinica);
        m.CorpoHtml.Should().Contain("<p>Olá, Ana. Sua parcela vence amanhã.</p>", "o modelo configurável entra como está")
            .And.Contain("Lembrete da clínica").And.Contain("Para falar com a clínica: (21) 0000-0000");
        m.CorpoTexto.Should().StartWith("Lembrete da clínica").And.Contain("Sua parcela vence amanhã").And.Contain(MolduraDoEmail.AvisoAutomatico);
    }

    [Fact]
    public void Email_de_teste_na_moldura()
    {
        var c = VerificacaoDoEmail.CorpoDoTeste("Renata Gestora", "21/11/2026 às 10:00");
        c.Html.Should().Contain("E-mail de teste").And.Contain("Renata Gestora").And.Contain(MolduraDoEmail.AvisoAutomatico);
        c.Texto.Should().Contain("pedido por Renata Gestora em 21/11/2026 às 10:00");
    }
}
