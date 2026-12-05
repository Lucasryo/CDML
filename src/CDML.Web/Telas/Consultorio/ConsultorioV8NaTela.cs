using CDML.Aplicacao.Consultorio;

namespace CDML.Web.Contratos;

// Consultório v8 na tela: procedimentos com valor, retorno em N dias, sinais no tempo e a agenda do próprio médico. As formas
// de leitura são as do núcleo (CDML.Aplicacao.Consultorio.ContratosV8); a regra mora lá. O ato devolve ResultadoDaAcao
// (recusado = nada gravado, com a frase junto do campo).

/// <summary>A previsão da ausência (quem ela alcança) ou a recusa.</summary>
public sealed record PrevisaoDaAusenciaNaTela(ResultadoDaAcao Resultado, PrevisaoDaAusencia? Previsao);

/// <summary>O resumo do dia ou a recusa.</summary>
public sealed record ResumoNaTela(ResultadoDaAcao Resultado, ResumoDoDia? Resumo);

public interface IConsultorioV8NaTela
{
    Task<IReadOnlyList<ProcedimentoDaTabela>> ProcedimentosDaTabelaAsync(Guid? atendimentoId = null, CancellationToken ct = default);

    /// <summary>Nulo para quem não atende este atendimento.</summary>
    Task<ContaDoAtendimento?> ContaAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>Campos: procedimento, quantidade.</summary>
    Task<ResultadoDaAcao> MarcarProcedimentoAsync(Guid atendimentoId, Guid precoId, int quantidade, CancellationToken ct = default);

    Task<ResultadoDaAcao> RemoverProcedimentoAsync(Guid atendimentoId, Guid procedimentoId, CancellationToken ct = default);

    /// <summary>Campos: dias, orientacao.</summary>
    Task<ResultadoDaAcao> PedirRetornoAsync(Guid atendimentoId, RetornoInformado retorno, CancellationToken ct = default);

    Task<RetornoPedido?> RetornoAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>Campo: glicemia.</summary>
    Task<ResultadoDaAcao> RegistrarGlicemiaAsync(Guid atendimentoId, int? valor, bool jejum, CancellationToken ct = default);

    /// <summary>Nulo para quem não lê o prontuário (a tela esconde o bloco).</summary>
    Task<SinaisNoTempo?> SinaisNoTempoAsync(Guid pacienteId, CancellationToken ct = default);

    Task<IReadOnlyList<BloqueioNaMinhaAgenda>> BloqueiosAsync(CancellationToken ct = default);

    /// <summary>Campos: de, ate, horaDe, horaAte, motivo.</summary>
    Task<ResultadoDaAcao> BloquearAsync(BloqueioInformado bloqueio, CancellationToken ct = default);

    Task<ResultadoDaAcao> TirarBloqueioAsync(Guid bloqueioId, CancellationToken ct = default);

    /// <summary>Campos: data, tipo, saiAs.</summary>
    Task<PrevisaoDaAusenciaNaTela> PreverAusenciaAsync(AusenciaInformada ausencia, CancellationToken ct = default);

    /// <summary>Campos: data, tipo, saiAs, motivo.</summary>
    Task<ResultadoDaAcao> AvisarAusenciaAsync(AusenciaInformada ausencia, CancellationToken ct = default);

    Task<IReadOnlyList<AusenciaNaMinhaAgenda>> AusenciasAsync(CancellationToken ct = default);

    Task<ResumoNaTela> ResumoDoDiaAsync(CancellationToken ct = default);
}
