using Bunit;
using CDML.Aplicacao.Portal;
using CDML.Web.Telas.Recepcao;
using CDML.Web.Telas.Recepcao.Portal;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v86: a tela "Acesso gerado" e a folha de acesso mostram o endereço EXATO da entrada do portal (em destaque, com QR e o botão
/// "Abrir o portal"); "Gerar nova senha" sobre um acesso que já existe pede confirmação antes, porque invalida a senha entregue.
/// Dados fictícios da prévia.
/// </summary>
public class AcessoGeradoDoPortalTelaTests : ContextoDasTelas
{
    private static void AbrirPortal(IRenderedComponent<Pacientes> t, string nome)
    {
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        NaFila(t, () => NaLista(t, "tr[data-linha]", l => l.TextContent.Contains(nome, StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll(".sobreposto [data-acao=acesso-portal]").Count > 0);
        NaFila(t, () => t.Find(".sobreposto [data-acao=acesso-portal]").Click());
        Esperar(t, () => t.FindAll("[data-no-lugar=portal] [data-acao=gerar-portal]").Count == 1);
        // Nunca pop-out sobre pop-out: o acesso abre NO LUGAR da ficha, dentro do mesmo pop-out.
        t.FindAll(".sobreposto").Should().ContainSingle("o acesso ao portal troca o conteúdo da ficha, não abre outro pop-out");
        t.Find(".sobreposto [data-no-lugar=portal]").Should().NotBeNull();
    }

    [Fact]
    public void Acesso_gerado_mostra_o_endereco_do_portal_e_a_nova_senha_pede_confirmacao()
    {
        var t = RenderComponent<Pacientes>();
        AbrirPortal(t, "José Roberto Alves");
        NaFila(t, () => t.Find("[data-no-lugar=portal] [data-acao=gerar-portal]").Click());
        Esperar(t, () => t.FindAll("[data-acesso-gerado]").Count == 1);
        t.Find("[data-endereco-do-portal]").TextContent.Should().EndWith("/portal/entrar").And.NotStartWith("http");
        t.Find("[data-endereco-do-portal-gerado] svg.qr").GetAttribute("aria-label").Should().Contain("portal do paciente");
        t.Find("[data-acao=abrir-portal]").GetAttribute("href").Should().EndWith("/portal/entrar");
        var primeiraSenha = t.Find("[data-acesso-gerado] [data-senha]").TextContent;
        primeiraSenha.Should().MatchRegex("^[A-Za-z2-9]{4}-[A-Za-z2-9]{4}-[A-Za-z2-9]{2}$");

        // Já tem acesso: o primeiro clique só avisa (prova negativa: nada gerado); o segundo gera.
        // "Voltar à ficha" devolve a ficha no mesmo pop-out.
        NaFila(t, () => t.Find("[data-no-lugar=portal] [data-acao=voltar-no-lugar]").Click());
        Esperar(t, () => t.FindAll("[data-no-lugar]").Count == 0 && t.FindAll(".sobreposto [data-acao=acesso-portal]").Count > 0);
        NaFila(t, () => t.Find(".sobreposto [data-acao=acesso-portal]").Click());
        Esperar(t, () => t.FindAll("[data-no-lugar=portal] [data-acao=gerar-portal]").Count == 1);
        NaFila(t, () => t.Find("[data-no-lugar=portal] [data-acao=gerar-portal]").Click());
        Esperar(t, () => t.FindAll("[data-confirmar-nova-senha]").Count == 1);
        t.FindAll("[data-acesso-gerado]").Should().BeEmpty("o primeiro clique não gera a senha nova");
        t.Find("[data-no-lugar=portal] [data-acao=gerar-portal]").TextContent.Should().Contain("mesmo assim");
        NaFila(t, () => t.Find("[data-no-lugar=portal] [data-acao=gerar-portal]").Click());
        Esperar(t, () => t.FindAll("[data-acesso-gerado]").Count == 1);
        t.Find("[data-acesso-gerado] [data-senha]").TextContent.Should().NotBe(primeiraSenha);
    }

    [Fact]
    public void Folha_de_acesso_traz_o_endereco_exato_com_qr_e_avisa_que_nova_senha_invalida_a_folha()
    {
        var id = Guid.NewGuid();
        Services.GetRequiredService<CofreDaFolhaDeAcesso>()
            .Guardar(new AcessoGerado(id, "Clara Fictícia Senha", "clara.senha", "K7mP-4xQa-9w", EntregaDaSenha.SemEmail, null, null));
        var t = RenderComponent<FolhaDeAcessoAoPortal>(p => p.Add(f => f.Id, id));
        t.Find("[data-folha-de-acesso] [data-endereco-do-portal]").TextContent.Should().EndWith("/portal/entrar");
        t.Find("[data-folha-de-acesso] svg.qr").Should().NotBeNull();
        t.Find("[data-aviso-nova-senha]").TextContent.Should().Contain("nova senha");
        t.Find("[data-senha]").TextContent.Should().Be("K7mP-4xQa-9w");
    }
}
