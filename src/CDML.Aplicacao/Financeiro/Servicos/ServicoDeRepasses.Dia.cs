using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// O repasse do dia (docs/decisoes/financeiro-repasses.md, item 18): o particular atendido e pago num dia, fechado pelo MESMO motor
/// do mês (<see cref="MotorDoRepasseParticular.CalcularDoDia"/>). O mesmo atendimento nunca entra em dois fechamentos: as chaves já
/// fechadas (dia ou mês) ficam de fora do cálculo, e o banco recusa a chave repetida.
/// </summary>
public sealed partial class ServicoDeRepasses
{
    public Task<ResumoDoDia> ResumirDiaAsync(DateOnly dia, CancellationToken ct = default) => throw new NotImplementedException();

    public Task<PreviaDoDia?> CalcularPreviaDoDiaAsync(Guid profissionalId, DateOnly dia, CancellationToken ct = default) => throw new NotImplementedException();

    public Task<Resultado<Guid>> FecharDiaAsync(PedidoDeFechamentoDoDia pedido, CancellationToken ct = default) => throw new NotImplementedException();

    public Task<PreviaDoLoteDeRepasse> PreverLoteDoDiaAsync(DateOnly dia, CancellationToken ct = default) => throw new NotImplementedException();

    public Task<Resultado<ResultadoDoLoteDeRepasse>> FecharDiaEmLoteAsync(PedidoDeFechamentoDoDiaEmLote pedido, CancellationToken ct = default) => throw new NotImplementedException();
}
