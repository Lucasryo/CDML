using CDML.Aplicacao.Financeiro.Particular;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Pacotes sobre <see cref="IServicoDePacotes"/>: só tradução do resultado (o erro fica no nome do campo do motor).</summary>
public sealed class PacotesSobreOMotor(IServicoDePacotes servico) : IPacotesNaTela
{
    public Task<IReadOnlyList<PacoteNoCatalogo>> CatalogoAsync(bool soAtivos = true, CancellationToken ct = default) => servico.CatalogoAsync(soAtivos, ct);

    public async Task<ResultadoDaAcao> IncluirNoCatalogoAsync(NovoPacoteDoCatalogo pacote, CancellationToken ct = default)
    {
        var r = await servico.IncluirNoCatalogoAsync(pacote, ct);
        return PendenciasSobreOMotor.Traduzir(r, "Pacote incluído no catálogo.", r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> EncerrarNoCatalogoAsync(Guid catalogoId, CancellationToken ct = default) =>
        PendenciasSobreOMotor.Traduzir(await servico.EncerrarNoCatalogoAsync(catalogoId, ct), "O pacote saiu do catálogo. O que já foi vendido continua valendo.", catalogoId);

    public async Task<ResultadoDaAcao> VenderAsync(VendaDePacote venda, CancellationToken ct = default)
    {
        var r = await servico.VenderAsync(venda, ct);
        return PendenciasSobreOMotor.Traduzir(r, venda.Recebimento is null ? "Pacote vendido. A conta a receber já está no financeiro." : "Pacote vendido e a primeira parcela recebida.", r.Sucesso ? r.Valor : null);
    }

    public Task<IReadOnlyList<PacoteDoPacienteNaTela>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default) => servico.DoPacienteAsync(pacienteId, ct);

    public async Task<ResultadoDaAcao> DevolverSessaoAsync(Guid consumoId, string? motivo, CancellationToken ct = default) =>
        PendenciasSobreOMotor.Traduzir(await servico.DevolverSessaoAsync(consumoId, motivo ?? string.Empty, ct), "A sessão voltou ao pacote.", consumoId);

    public async Task<ResultadoDaAcao> ConverterOrcamentoAsync(Guid orcamentoId, Guid catalogoId, int parcelas, CancellationToken ct = default)
    {
        var r = await servico.ConverterOrcamentoAsync(orcamentoId, catalogoId, parcelas, ct);
        return PendenciasSobreOMotor.Traduzir(r, "O orçamento virou pacote. A conta a receber já está no financeiro.", r.Sucesso ? r.Valor : null);
    }

    public async Task<CancelamentoNaTela> PreverCancelamentoAsync(Guid pacoteId, CancellationToken ct = default)
    {
        var r = await servico.PreverCancelamentoAsync(pacoteId, ct);
        return new(PendenciasSobreOMotor.Traduzir(r, string.Empty, pacoteId), r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> CancelarComDevolucaoAsync(CancelamentoDoPacote cancelamento, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cancelamento);
        return PendenciasSobreOMotor.Traduzir(await servico.CancelarComDevolucaoAsync(cancelamento, ct), "Pacote cancelado. A devolução saiu pelo estorno.", cancelamento.PacoteId);
    }

    public async Task<ResultadoDaAcao> PedirCancelamentoAsync(Guid pacoteId, string? motivo, CancellationToken ct = default) =>
        PendenciasSobreOMotor.Traduzir(await servico.PedirCancelamentoAsync(pacoteId, motivo ?? string.Empty, ct), "Cancelamento pedido. O financeiro faz a devolução.", pacoteId);

    public Task<IReadOnlyList<PacoteComPedidoDeCancelamento>> PedidosDeCancelamentoAsync(CancellationToken ct = default) => servico.PedidosDeCancelamentoAsync(ct);

    public async Task<ResultadoDaAcao> TransferirAsync(Guid pacoteId, Guid pacienteId, string? motivo, CancellationToken ct = default) =>
        PendenciasSobreOMotor.Traduzir(await servico.TransferirAsync(pacoteId, pacienteId, motivo ?? string.Empty, ct), "Pacote transferido para o paciente certo.", pacoteId);

    public Task<DevolucaoDoPacote?> ComprovanteDaDevolucaoAsync(Guid pacoteId, CancellationToken ct = default) => servico.ComprovanteDaDevolucaoAsync(pacoteId, ct);
}
