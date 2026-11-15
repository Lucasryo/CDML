using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Recepcao;

namespace CDML.Testes.Recepcao;

/// <summary>A porta do WhatsApp de mentira: guarda cada pedido e responde o que o teste escolher. Nunca fala com a Meta.</summary>
public sealed class WhatsAppFalso : IEnvioDeWhatsApp
{
    private int _n;

    public List<(FinalidadeDaMensagem Finalidade, PedidoDeWhatsApp Pedido)> Pedidos { get; } = [];

    /// <summary>O que a próxima chamada devolve. Padrão: aceita, com um id novo.</summary>
    public Func<PedidoDeWhatsApp, RespostaDoWhatsApp> Responder { get; set; } = _ => null!;

    public ModoDoEnvioDeWhatsApp Modo { get; set; } = ModoDoEnvioDeWhatsApp.CloudApi;

    public bool Configurado { get; set; } = true;

    public IReadOnlyList<string> Pendencias => Configurado ? [] : ["Falta configurar (teste)."];

    public string? NumeroExibido => null;

    public string NomeDoModelo(FinalidadeDaMensagem finalidade) => ModelosDoWhatsApp.De(finalidade).NomePadrao;

    public Task<RespostaDoWhatsApp> EnviarConfirmacaoAsync(PedidoDeWhatsApp pedido, CancellationToken ct = default) =>
        Task.FromResult(Registrar(FinalidadeDaMensagem.ConfirmacaoDeHorario, pedido));

    public Task<RespostaDoWhatsApp> EnviarOfertaDeVagaAsync(PedidoDeWhatsApp pedido, CancellationToken ct = default) =>
        Task.FromResult(Registrar(FinalidadeDaMensagem.OfertaDeVaga, pedido));

    private RespostaDoWhatsApp Registrar(FinalidadeDaMensagem finalidade, PedidoDeWhatsApp pedido)
    {
        Pedidos.Add((finalidade, pedido));
        return Responder(pedido) ?? new RespostaDoWhatsApp(DesfechoExterno.Sucesso, $"wamid.TESTE{Interlocked.Increment(ref _n)}", null);
    }
}
