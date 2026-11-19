using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Contratos;

// Recepção v8, parte A, na tela: orçamento do particular, foto pela webcam, responsável e espera do
// dia. As leituras são as do motor (ServicoDaRecepcaoV8A); os atos devolvem ResultadoDaAcao (recusado = nada gravado).

public interface IRecepcaoV8ANaTela
{
    Task<IReadOnlyList<OrcamentoNaTela>> OrcamentosAsync(CancellationToken ct = default);

    /// <summary>Os preços vigentes para o orçamento, com a permissão da recepção (B38).</summary>
    Task<IReadOnlyList<PrecoNaTabela>> PrecosDoOrcamentoAsync(CancellationToken ct = default);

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
