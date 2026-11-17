using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Contratos;

// Recepção v8, parte A, na tela: senha por ordem de chegada, orçamento do particular, foto pela webcam, responsável e espera do
// dia. As leituras são as do motor (ServicoDaRecepcaoV8A); os atos devolvem ResultadoDaAcao (recusado = nada gravado).

/// <summary>A senha emitida (para imprimir) ou a recusa.</summary>
public sealed record SenhaEmitidaNaTela(ResultadoDaAcao Resultado, SenhaEmitida? Senha);

public interface IRecepcaoV8ANaTela
{
    Task<FilaDeSenhas> SenhasAsync(CancellationToken ct = default);

    /// <summary>Campo: Nome.</summary>
    Task<SenhaEmitidaNaTela> EmitirSenhaAsync(string? nome, Guid? pacienteId, bool preferencial, CancellationToken ct = default);

    /// <summary>Campo: Sala. A mensagem do feito diz o que o painel mostra.</summary>
    Task<ResultadoDaAcao> ChamarSenhaAsync(Guid senhaId, string? sala, CancellationToken ct = default);

    Task<ResultadoDaAcao> EncerrarSenhaAsync(Guid senhaId, bool atendida, CancellationToken ct = default);

    Task<IReadOnlyList<SenhaNoPainel>> SenhasNoPainelAsync(CancellationToken ct = default);

    Task<IReadOnlyList<OrcamentoNaTela>> OrcamentosAsync(CancellationToken ct = default);

    Task<OrcamentoNaTela?> OrcamentoAsync(Guid id, CancellationToken ct = default);

    /// <summary>Campos: Nome, Itens, Desconto, Validade, Observacao. O Id volta em Id.</summary>
    Task<ResultadoDaAcao> CriarOrcamentoAsync(NovoOrcamento novo, CancellationToken ct = default);

    Task<ResultadoDaAcao> ConverterOrcamentoAsync(Guid orcamentoId, Guid agendamentoId, CancellationToken ct = default);

    Task<ResultadoDaAcao> RecusarOrcamentoAsync(Guid orcamentoId, CancellationToken ct = default);

    Task<FotoNaTela?> FotoAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Campo: Foto.</summary>
    Task<ResultadoDaAcao> SalvarFotoAsync(Guid pacienteId, byte[]? conteudo, string? tipo, CancellationToken ct = default);

    Task<ResponsavelDoPaciente?> ResponsavelAsync(Guid pacienteId, CancellationToken ct = default);

    Task<ResponsavelDoPaciente?> ResponsavelDoHorarioAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<EsperaDoDia> EsperaDoDiaAsync(CancellationToken ct = default);
}
