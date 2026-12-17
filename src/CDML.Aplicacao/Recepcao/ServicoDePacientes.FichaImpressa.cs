using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

public sealed partial class ServicoDePacientes
{
    /// <summary>
    /// A ficha cadastral para imprimir (dono, 17/12/2026, issue #10): só quem tem Recepcao.ImprimirFicha. A trilha ("ficha
    /// impressa", quem e quando) entra no mesmo salvamento da leitura.
    /// </summary>
    public Task<Resultado<FichaImpressa>> ImprimirFichaAsync(Guid pacienteId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ImprimirFicha, async () =>
        {
            var ficha = await ObterAsync(pacienteId, ct).ConfigureAwait(false)
                ?? throw new NaoEncontradoException("Paciente não encontrado: volte a Pacientes e procure pelo nome.", "paciente");
            Auditar("paciente.ficha-impressa", nameof(Paciente), pacienteId, $"Ficha cadastral de {ficha.Dados.Nome} impressa");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return RegrasDaFichaImpressa.Montar(ficha, Agora);
        }, ct);
}
