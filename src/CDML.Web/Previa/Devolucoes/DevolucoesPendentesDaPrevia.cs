using CDML.Aplicacao.Recepcao;

namespace CDML.Web.Previa;

/// <summary>A prévia não tem o que devolver: a faixa não aparece.</summary>
public sealed class DevolucoesPendentesDaPrevia : IDevolucoesPendentes
{
    public Task<IReadOnlyList<DevolucaoPendente>> ListarAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DevolucaoPendente>>([]);
}
