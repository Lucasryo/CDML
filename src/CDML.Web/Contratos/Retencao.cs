using CDML.Aplicacao.Recepcao.Retencao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Contratos;

/// <summary>O lote enviado (ou recusado antes de sair nada), para a tela dizer o que aconteceu.</summary>
public sealed record LoteNaTela(ResultadoDaAcao Resultado, LoteDeConvites? Lote);

/// <summary>A prévia do lote, ou a frase de por que não dá para preparar.</summary>
public sealed record PreviaNaTela(ResultadoDaAcao Resultado, PreviaDoLote? Previa);

/// <summary>
/// Recepção › Pacientes para voltar (antiga Retenção): as regras da clínica, quem caiu em cada uma, o convite pelo WhatsApp (um ou em lote), o contato registrado,
/// a dispensa, o "não receber mais", o aceite do convite e o resultado. Só tradução: a regra está no motor
/// (<see cref="IServicoDaRetencao"/>).
/// </summary>
public interface IRetencaoNaTela
{
    Task<PainelDaRetencao> PainelAsync(Guid? regraId, FiltroDaRetencao? filtro = null, CancellationToken ct = default);

    Task<ResultadoDaRetencao> ResultadoAsync(DateOnly desde, CancellationToken ct = default);

    Task<PreviaNaTela> PreviaDoLoteAsync(Guid regraId, IReadOnlyCollection<Guid>? pacientes, CancellationToken ct = default);

    Task<LoteNaTela> ConvidarAsync(Guid regraId, IReadOnlyCollection<Guid> pacientes, CancellationToken ct = default);

    Task<ResultadoDaAcao> RegistrarContatoAsync(Guid regraId, Guid pacienteId, MeioDoConvite meio, RespostaAoConvite resposta, string? resumo, CancellationToken ct = default);

    Task<ResultadoDaAcao> DispensarAsync(Guid regraId, Guid pacienteId, string? motivo, DateOnly? ate, CancellationToken ct = default);

    Task<ResultadoDaAcao> NaoReceberMaisAsync(Guid pacienteId, MotivoDeNaoReceber motivo, string? observacao, CancellationToken ct = default);

    Task<ResultadoDaAcao> RegistrarAceiteAsync(Guid pacienteId, bool aceita, string? origem, CancellationToken ct = default);

    Task<OpcoesDaRegra> OpcoesDaRegraAsync(CancellationToken ct = default);

    Task<ResultadoDaAcao> SalvarRegraAsync(Guid? regraId, DadosDaRegraDeRetencao dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> DesativarRegraAsync(Guid regraId, CancellationToken ct = default);

    Task<ResultadoDaAcao> ReativarRegraAsync(Guid regraId, CancellationToken ct = default);

    Task<ResultadoDaAcao> SalvarEnvioAsync(bool convitesLigados, decimal? precoPorMensagem, CancellationToken ct = default);
}
