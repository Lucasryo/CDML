using System.Net;
using CDML.Aplicacao.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia;
using CDML.Testes.Acesso.Apoio;
using CDML.Web.Portal;
using CDML.Web.Portal.Paginas;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Acesso;

/// <summary>
/// v115, revisão do PR #24, pelas páginas de verdade (HTTP, cookie, antiforgery) sobre PostgreSQL: o link do orçamento aberto no
/// PRIMEIRO acesso volta ao orçamento depois de criar a senha; o "/portal/sair" chamado por um site de fora não derruba a sessão.
/// Prova negativa (feita): sem levar a volta à nova senha, ou sem conferir o Sec-Fetch-Site no sair, estes testes caem. Dados fictícios.
/// </summary>
public class PortalVoltaESairTests
{
    private const string Usuario = "bia.portal@exemplo.invalid";
    private const string Provisoria = "Prov!soria6789Cd";
    private const string Nova = "outra frase de chuva de inverno";

    private static async Task SemearAsync(HospedeiroDeTeste hospedeiro)
    {
        using var escopo = hospedeiro.Servicos.CreateScope();
        var banco = escopo.ServiceProvider.GetRequiredService<BancoCdml>();
        var hash = escopo.ServiceProvider.GetRequiredService<IHashDeSenha>();
        var agora = hospedeiro.Relogio.Agora;
        var paciente = Contraparte.Criar(TipoDeContraparte.Paciente, "Bia Fictícia Portal", null, agora);
        banco.Add(paciente);
        banco.Add(AcessoDoPaciente.Criar(paciente.Id, Usuario, hash.Calcular(Provisoria), "Joana Recepção", agora));
        await banco.SaveChangesAsync();
    }

    [FatoComPostgres]
    public async Task O_link_do_orcamento_aberto_no_primeiro_acesso_volta_ao_orcamento_depois_da_senha_nova()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        await SemearAsync(hospedeiro);
        using var navegador = hospedeiro.NovoNavegador();
        var link = $"/portal/orcamento/{EnvioDoOrcamento.GerarToken()}";
        var volta = Uri.EscapeDataString(link);

        var entrada = (await navegador.AbrirAsync(link)).Destino;
        entrada.Should().Be($"/portal/entrar?volta={volta}");
        await navegador.AbrirAsync(entrada!);
        var depoisDeEntrar = (await navegador.EnviarAsync(entrada!, ("Dados.Usuario", Usuario), ("Dados.Senha", Provisoria))).Destino;
        depoisDeEntrar.Should().Be($"/portal/nova-senha?volta={volta}", "o primeiro acesso cria a senha, mas leva junto o orçamento");
        (await navegador.AbrirAsync(link)).Destino.Should().Be($"/portal/nova-senha?volta={volta}", "com a troca pendente, o link também passa pela senha nova");

        (await navegador.AbrirAsync(depoisDeEntrar!)).Html.Should().Contain("Crie a sua senha");
        (await navegador.EnviarAsync(depoisDeEntrar!, ("Dados.Nova", Nova), ("Dados.Confirmacao", Nova))).Destino
            .Should().Be(link, "criada a senha, o paciente volta ao orçamento que abriu");
    }

    [Fact]
    public void A_senha_nova_so_leva_a_volta_do_link_de_um_orcamento()
    {
        var link = $"/portal/orcamento/{EnvioDoOrcamento.GerarToken()}";
        EnderecoDoPortal.NovaSenha(link).Should().Be($"/portal/nova-senha?volta={Uri.EscapeDataString(link)}");
        EnderecoDoPortal.NovaSenha(null).Should().Be("/portal/nova-senha");
        EnderecoDoPortal.NovaSenha("/portal/documentos").Should().Be("/portal/nova-senha", "só o link do orçamento volta");
        EnderecoDoPortal.NovaSenha("https://exemplo.invalid/portal/orcamento/x").Should().Be("/portal/nova-senha", "nunca um endereço de fora");
    }

    [FatoComPostgres]
    public async Task Sair_pedido_por_um_site_de_fora_nao_derruba_a_sessao_e_o_botao_do_portal_sai()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        await SemearAsync(hospedeiro);
        using var navegador = hospedeiro.NovoNavegador();
        await navegador.AbrirAsync("/portal/entrar");
        (await navegador.EnviarAsync("/portal/entrar", ("Dados.Usuario", Usuario), ("Dados.Senha", Provisoria))).Destino.Should().Be("/portal/nova-senha");

        async Task<HttpResponseMessage> SairAsync(string? site)
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Get, "/portal/sair");
            if (site is not null) pedido.Headers.Add("Sec-Fetch-Site", site);
            return await navegador.PedirAsync(pedido);
        }

        // Um link, uma imagem ou um redirecionamento de outro site: 403 com a frase, e a sessão continua.
        foreach (var site in new[] { "cross-site", "same-site" })
        {
            using var deFora = await SairAsync(site);
            deFora.StatusCode.Should().Be(HttpStatusCode.Forbidden, site);
            WebUtility.HtmlDecode(await deFora.Content.ReadAsStringAsync()).Should().Contain(SairDoPortal.FraseDeFora).And.Contain("data-sair-recusado");
            (await navegador.AbrirAsync("/portal/nova-senha")).Html.Should().Contain("Crie a sua senha", "a sessão do paciente continua");
        }

        // O botão "Sair" do próprio portal (same-origin) sai.
        using var doPortal = await SairAsync("same-origin");
        doPortal.StatusCode.Should().Be(HttpStatusCode.Redirect);
        doPortal.Headers.Location!.OriginalString.Should().EndWith("/portal/entrar?saiu=1");
        (await navegador.AbrirAsync("/portal/nova-senha")).Destino.Should().StartWith("/portal/entrar", "saiu de verdade");
    }

    [FatoComPostgres]
    public async Task Sair_pelo_endereco_digitado_tambem_sai()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        await SemearAsync(hospedeiro);
        using var navegador = hospedeiro.NovoNavegador();
        await navegador.AbrirAsync("/portal/entrar");
        await navegador.EnviarAsync("/portal/entrar", ("Dados.Usuario", Usuario), ("Dados.Senha", Provisoria));

        using var pedido = new HttpRequestMessage(HttpMethod.Get, "/portal/sair");
        pedido.Headers.Add("Sec-Fetch-Site", "none");
        using var digitado = await navegador.PedirAsync(pedido);
        digitado.StatusCode.Should().Be(HttpStatusCode.Redirect, "o endereço digitado ou o favorito vale (none)");
        (await navegador.AbrirAsync("/portal/nova-senha")).Destino.Should().StartWith("/portal/entrar");
    }
}
