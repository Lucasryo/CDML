using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using CDML.Aplicacao.Portas;

namespace CDML.Testes.Integracoes;

/// <summary>HttpMessageHandler de mentira: nenhum teste sai para a rede. Guarda cada pedido e o corpo.</summary>
internal sealed class ManipuladorFalso(Func<HttpRequestMessage, int, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
{
    public List<(HttpRequestMessage Pedido, string? Corpo)> Pedidos { get; } = [];

    public static ManipuladorFalso Responde(HttpStatusCode codigo, string corpo = "") =>
        new((_, _, _) => Task.FromResult(new HttpResponseMessage(codigo) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") }));

    public static ManipuladorFalso Lanca(Exception erro) => new((_, _, _) => Task.FromException<HttpResponseMessage>(erro));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var corpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Pedidos.Add((request, corpo));
        return await responder(request, Pedidos.Count, cancellationToken);
    }
}

internal sealed class FabricaFalsa(HttpMessageHandler manipulador, string endereco) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(manipulador, disposeHandler: false) { BaseAddress = new Uri(endereco) };
}

internal sealed class RelogioFalso : IRelogio
{
    public DateTimeOffset Agora { get; set; } = new(2026, 11, 12, 10, 30, 0, TimeSpan.FromHours(-3));

    public DateOnly Hoje => DateOnly.FromDateTime(Agora.DateTime);
}

internal static class Exemplos
{
    public static string Pasta([CallerFilePath] string arquivo = "") =>
        Path.Combine(Path.GetDirectoryName(arquivo)!, "Exemplos");

    public static Stream Abrir(string nome) => File.OpenRead(Path.Combine(Pasta(), nome));
}
