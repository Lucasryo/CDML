using CDML.Testes.Acesso.Apoio;
using CDML.Web.Entrada.Sessao;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Acesso;

/// <summary>
/// O "ver como" outro perfil existe SÓ na prévia (Telas__Previa=true). Montada como em produção, a aplicação não tem o
/// serviço, nem o teto das permissões, nem o endereço que escolhe o perfil.
/// </summary>
public class VerComoNaPreviaTests
{
    private static IEnumerable<string> Rotas(HospedeiroDeTeste h) =>
        h.Servicos.GetServices<EndpointDataSource>().SelectMany(d => d.Endpoints).OfType<RouteEndpoint>().Select(e => "/" + e.RoutePattern.RawText?.TrimStart('/'));

    [FatoComPostgres]
    public async Task Fora_da_previa_nao_ha_ver_como_nem_o_endereco_dele()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();

        hospedeiro.Servicos.GetService<VerComoNaPrevia>().Should().BeNull();
        hospedeiro.Servicos.GetService<ILimiteDePermissoes>().Should().BeNull();
        Rotas(hospedeiro).Should().NotContain(VerComoNaPrevia.Endereco);
    }

    [FatoComPostgres]
    public async Task Na_previa_o_endereco_existe_e_pede_sessao()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync(configuracao: new Dictionary<string, string?> { ["Telas:Previa"] = "true" });
        using var navegador = hospedeiro.NovoNavegador();

        hospedeiro.Servicos.GetService<VerComoNaPrevia>().Should().NotBeNull();
        Rotas(hospedeiro).Should().Contain(VerComoNaPrevia.Endereco);
        var resposta = await navegador.AbrirAsync(VerComoNaPrevia.Endereco + "?perfil=recepcao");
        resposta.Destino.Should().StartWith("/entrar", "sem sessão, nem na prévia se escolhe perfil");
    }
}
