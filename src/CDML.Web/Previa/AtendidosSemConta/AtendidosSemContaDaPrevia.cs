using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;

namespace CDML.Web.Previa;

/// <summary>A prévia não tem atendido sem conta: a faixa não aparece.</summary>
public sealed class AtendidosSemContaDaPrevia : IAtendidosSemConta
{
    public Task<IReadOnlyList<AtendidoSemConta>> ListarAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<AtendidoSemConta>>([]);

    public Task<Resultado> LancarAsync(Guid agendamentoId, decimal? valorCombinado = null, CancellationToken ct = default) =>
        Task.FromResult(Resultado.Falha("Na prévia não há conta para lançar."));
}
