using CDML.Testes.Acesso.Apoio;
using FluentAssertions;

namespace CDML.Testes.Acesso;

/// <summary>
/// v86, a causa na produção: o login do portal (nome.sobrenome) digitado duas vezes na entrada da EQUIPE, que respondeu "E-mail sem
/// cadastro"; ninguém abriu /portal/entrar. A entrada da equipe agora aponta o portal quando o digitado não é e-mail (sem consultar
/// conta nenhuma: não revela nada), e a entrada do portal não deixa o teclado do celular mexer na senha. Dados fictícios.
/// </summary>
public class EntradaDaEquipeComLoginDoPortalTests
{
    [FatoComPostgres]
    public async Task Login_do_portal_na_entrada_da_equipe_aponta_o_portal_e_e_mail_errado_nao()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var navegador = hospedeiro.NovoNavegador();

        await navegador.AbrirAsync("/entrar");
        var doPortal = await navegador.EnviarAsync("/entrar", ("Dados.Email", "clara.ficticia"), ("Dados.Senha", "K7mP-4xQa-9w"));
        doPortal.Html.Should().Contain("data-login-de-paciente").And.Contain("Login de paciente? O portal do paciente é em")
            .And.Contain("/portal/entrar\"").And.NotContain("E-mail sem cadastro");
        // QA de design (v86): o caminho para o portal é um botão de toque (48 no celular), não o link pequeno dentro da frase.
        doPortal.Html.Should().MatchRegex("<a class=\"botao [^\"]*botao--toque[^\"]*\" href=\"[^\"]*/portal/entrar\"[^>]*data-acao=\"ir-ao-portal\"");

        // Prova negativa: um e-mail (o login da equipe) segue a recusa de sempre, sem o aviso do portal.
        await navegador.AbrirAsync("/entrar");
        var daEquipe = await navegador.EnviarAsync("/entrar", ("Dados.Email", "nao.existe@clinica.exemplo"), ("Dados.Senha", "qualquer senha longa"));
        daEquipe.Html.Should().NotContain("data-login-de-paciente");
    }

    [FatoComPostgres]
    public async Task Entrada_do_portal_desliga_maiuscula_e_corretor_e_mostra_a_senha()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var navegador = hospedeiro.NovoNavegador();
        var html = (await navegador.AbrirAsync("/portal/entrar")).Html;
        html.Should().MatchRegex("id=\"pe-senha\"[^>]*autocapitalize=\"off\"[^>]*autocorrect=\"off\"[^>]*spellcheck=\"false\"");
        html.Should().Contain("data-mostrar-senha=\"#pe-senha\"");
    }
}
