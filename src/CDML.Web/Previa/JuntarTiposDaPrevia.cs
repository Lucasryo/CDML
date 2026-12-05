using CDML.Aplicacao.Cadastros.Servicos;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Previa;

/// <summary>A prévia não junta tipos: sem parecidos e sem candidatos.</summary>
public sealed class JuntarTiposDaPrevia : IJuntarTiposDeAtendimento
{
    private const string Frase = "Na prévia não se juntam tipos.";

    public Task<IReadOnlyList<TipoParecido>> ParecidosAsync(string? nome, TipoDeAgendamento? natureza = null, Guid? exceto = null, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<TipoParecido>>([]);

    public Task<IReadOnlyList<TipoParecido>> CandidatosAsync(Guid tipoId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TipoParecido>>([]);

    public Task<Resultado<PreviaDaJuncaoDeTipos>> PreverAsync(Guid ficaId, Guid saiId, CancellationToken ct = default) =>
        Task.FromResult(Resultado.Falha<PreviaDaJuncaoDeTipos>(Frase, null, MotivoDaFalha.Regra));

    public Task<Resultado> JuntarAsync(Guid ficaId, Guid saiId, string? motivo, CancellationToken ct = default) => Task.FromResult(Resultado.Falha(Frase));
}
