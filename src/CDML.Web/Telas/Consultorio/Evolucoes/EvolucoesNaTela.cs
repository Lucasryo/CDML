using CDML.Aplicacao.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Telas.Consultorio.Evolucoes;

/// <summary>As evoluções do paciente, ou a recusa com a frase (sem acesso, paciente que não existe).</summary>
public sealed record EvolucoesNaTela(ResultadoDaAcao Resultado, EvolucoesDoPaciente? Evolucoes);

/// <summary>O que vai para a folha A4, ou a recusa (recorte vazio, sem acesso).</summary>
public sealed record ImpressaoNaTela(ResultadoDaAcao Resultado, ImpressaoDeEvolucoes? Impressao);

/// <summary>A última evolução para copiar no atendimento de hoje, ou a recusa (sem evolução anterior).</summary>
public sealed record UltimaNaTela(ResultadoDaAcao Resultado, UltimaEvolucao? Ultima);

/// <summary>
/// As evoluções anteriores na tela (dono, 22/11/2026): ver e comparar no atendimento, imprimir em A4, copiar a última e os
/// modelos da evolução do médico. A regra é do motor (ServicoDasEvolucoes); a prévia monta o mesmo sobre os dados dela.
/// </summary>
public interface IEvolucoesNaTela
{
    Task<EvolucoesNaTela> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    Task<ImpressaoNaTela> ImprimirAsync(Guid pacienteId, IReadOnlyCollection<Guid>? escolhidas, DateOnly? de, DateOnly? ate, CancellationToken ct = default);

    Task<UltimaNaTela> CopiarUltimaAsync(Guid atendimentoId, CancellationToken ct = default);

    Task<IReadOnlyList<ModeloDaEvolucaoNaTela>> ModelosAsync(CancellationToken ct = default);
}
