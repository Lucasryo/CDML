namespace CDML.Web.Contratos;

/// <summary>Um aviso da central (o sino): o que pede ação, com a porta para a tela que resolve.</summary>
/// <param name="Chave">Identifica o aviso entre leituras (o mesmo aviso lido de novo tem a mesma chave).</param>
/// <param name="Tom">erro, atencao ou info: ordena do mais urgente ao menos e dá a cor do ponto.</param>
/// <param name="Quantidade">Quantas coisas o aviso resume; muda quando chega uma nova, e o aviso volta a ser novo.</param>
public sealed record AvisoDaCentral(string Chave, string Tom, string Titulo, string? Apoio, string Href, int Quantidade);

/// <summary>Os avisos de quem está na tela, do mais urgente ao menos. <paramref name="Incompleto"/>: uma das fontes não
/// pôde ser lida (a central diz isso; nunca finge que não há nada).</summary>
public sealed record AvisosDaCentral(IReadOnlyList<AvisoDaCentral> Itens, bool Incompleto);

/// <summary>
/// A central de avisos (O1). NÃO calcula nada: junta o que o sistema já calcula — a fila "Precisa de você" do Início
/// (IPainelFinanceiro, na ordem do motor) e as contagens do menu do faturamento (IContagensDoMenu) — e entrega só o que a
/// pessoa pode abrir (a permissão da tela de destino).
/// </summary>
public interface IAvisosDaCentral
{
    Task<AvisosDaCentral> LerAsync(CancellationToken ct = default);
}
