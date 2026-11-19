using CDML.Aplicacao.Consultorio;

namespace CDML.Web.Contratos;

/// <summary>O seletor "Profissional" das telas do consultório (quem pode ver o de todos escolhe quem ver).</summary>
public interface IVisaoDoConsultorioNaTela
{
    Task<VisaoDoConsultorio> LerAsync(CancellationToken ct = default);

    /// <summary>Nulo escolhe "todos".</summary>
    Task EscolherAsync(Guid? profissionalId, CancellationToken ct = default);
}
