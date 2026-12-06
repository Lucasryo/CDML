using CDML.Web.Entrada;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CDML.Testes.Acesso;

/// <summary>
/// DX 12: GET com efeito (ver como na prévia, primeiro uso da prévia, abrir anexo que grava a leitura, salas da teleconsulta) só vale
/// vindo do próprio sistema. O pedido de outro site para no filtro, com 403 e a frase; o efeito não roda.
/// </summary>
public class OrigemDoPedidoTests
{
    private static DefaultHttpContext Pedido(string? secFetchSite)
    {
        var http = new DefaultHttpContext();
        var servicos = new ServiceCollection();
        servicos.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        http.RequestServices = servicos.BuildServiceProvider();
        if (secFetchSite is not null) http.Request.Headers[OrigemDoPedido.Cabecalho] = secFetchSite;
        return http;
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("same-origin", true)]
    [InlineData("SAME-ORIGIN", true)]
    [InlineData("none", true)]
    [InlineData("cross-site", false)]
    [InlineData("same-site", false)]
    public void So_o_proprio_sistema_o_endereco_digitado_ou_o_navegador_antigo_valem(string? cabecalho, bool vale) =>
        OrigemDoPedido.Confiavel(Pedido(cabecalho).Request).Should().Be(vale);

    [Theory]
    [InlineData("cross-site", false)]
    [InlineData("same-site", false)]
    [InlineData("same-origin", true)]
    [InlineData("none", true)]
    [InlineData(null, true)]
    public async Task O_filtro_so_deixa_o_efeito_rodar_quando_a_origem_vale(string? cabecalho, bool roda)
    {
        var http = Pedido(cabecalho);
        var rodou = false;
        var resultado = await OrigemDoPedido.FiltrarAsync(new DefaultEndpointFilterInvocationContext(http), _ =>
        {
            rodou = true;
            return ValueTask.FromResult<object?>(Results.NoContent());
        }, "Frase de teste.");

        rodou.Should().Be(roda);
        if (roda) return;
        http.Response.Body = new MemoryStream();
        await ((IResult)resultado!).ExecuteAsync(http);
        http.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        http.Response.Body.Position = 0;
        using var leitor = new StreamReader(http.Response.Body);
        (await leitor.ReadToEndAsync()).Should().Be("Frase de teste.");
    }
}
