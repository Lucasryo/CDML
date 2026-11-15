using CDML.Aplicacao.Faturamento;

namespace CDML.Web.Contratos;

/// <summary>
/// Os lotes de guias na tela (Auditoria e lotes, aba Lotes). A regra mora no motor (IServicoDeLotes, MontagemDoLote); a
/// ligação só traduz. O sistema GERA o arquivo; quem entrega no portal é a pessoa, que registra a entrega aqui.
/// </summary>
public interface ILotesNaTela
{
    Task<PainelDosLotes> LerAsync(CancellationToken ct = default);

    Task<DetalheDoLote?> DetalharAsync(Guid loteId, CancellationToken ct = default);

    /// <summary>O XML exatamente como foi gerado; nulo se o lote não existe mais.</summary>
    Task<ArquivoGerado?> ArquivoAsync(Guid loteId, CancellationToken ct = default);

    /// <summary>Gera os lotes dos pedidos (lista vazia: todas as baixadas sem lote). Tudo ou nada.</summary>
    Task<ResultadoDaGeracaoDeLotes> GerarAsync(IReadOnlyList<PedidoDeLote> pedidos, CancellationToken ct = default);

    /// <summary>Campos: Data, Protocolo.</summary>
    Task<ResultadoDaAcao> RegistrarEntregaAsync(Guid loteId, DateOnly? data, string? protocolo, CancellationToken ct = default);

    /// <summary>Campo: Motivo.</summary>
    Task<ResultadoDaAcao> CancelarAsync(Guid loteId, string? motivo, CancellationToken ct = default);
}

/// <summary>
/// A geração na tela. Recusada: <see cref="Mensagem"/> resume e <see cref="Falhas"/> diz, uma por linha, qual guia e o quê;
/// nenhum lote foi gravado.
/// </summary>
public sealed record ResultadoDaGeracaoDeLotes(bool Ok, string Mensagem, IReadOnlyList<string> Falhas, LotesGerados? Lotes = null);
