using CDML.Aplicacao.Financeiro.Particular;

namespace CDML.Web.Contratos;

/// <summary>
/// O que a tela de Pacotes (e o orçamento) pede: o catálogo, a venda no balcão, os pacotes de um paciente com o saldo "N de M",
/// a devolução de sessão e a conversão do orçamento. Os registros são os da aplicação; a tela só desenha.
/// </summary>
public interface IPacotesNaTela
{
    Task<IReadOnlyList<PacoteNoCatalogo>> CatalogoAsync(bool soAtivos = true, CancellationToken ct = default);

    Task<ResultadoDaAcao> IncluirNoCatalogoAsync(NovoPacoteDoCatalogo pacote, CancellationToken ct = default);

    Task<ResultadoDaAcao> EncerrarNoCatalogoAsync(Guid catalogoId, CancellationToken ct = default);

    Task<ResultadoDaAcao> VenderAsync(VendaDePacote venda, CancellationToken ct = default);

    Task<IReadOnlyList<PacoteDoPacienteNaTela>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    Task<ResultadoDaAcao> DevolverSessaoAsync(Guid consumoId, string? motivo, CancellationToken ct = default);

    Task<ResultadoDaAcao> ConverterOrcamentoAsync(Guid orcamentoId, Guid catalogoId, int parcelas, CancellationToken ct = default);

    /// <summary>A conta do cancelamento antes de cancelar (só quem estorna); recusada, o resultado diz por quê.</summary>
    Task<CancelamentoNaTela> PreverCancelamentoAsync(Guid pacoteId, CancellationToken ct = default);

    Task<ResultadoDaAcao> CancelarComDevolucaoAsync(CancelamentoDoPacote cancelamento, CancellationToken ct = default);

    Task<ResultadoDaAcao> PedirCancelamentoAsync(Guid pacoteId, string? motivo, CancellationToken ct = default);

    Task<IReadOnlyList<PacoteComPedidoDeCancelamento>> PedidosDeCancelamentoAsync(CancellationToken ct = default);

    /// <summary>v118 (A4): o pacote vendido ao paciente errado passa para o certo.</summary>
    Task<ResultadoDaAcao> TransferirAsync(Guid pacoteId, Guid pacienteId, string? motivo, CancellationToken ct = default);

    Task<DevolucaoDoPacote?> ComprovanteDaDevolucaoAsync(Guid pacoteId, CancellationToken ct = default);
}

public sealed record CancelamentoNaTela(ResultadoDaAcao Resultado, CancelamentoPrevisto? Conta);
