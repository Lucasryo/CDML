using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Contratos;

/// <summary>
/// A mesa da secretária na tela inicial da recepção (docs/decisoes/recepcao-mesa-da-secretaria.md): os profissionais do dia,
/// os imprevistos com as ações em lote, a linha do tempo e a passagem de turno. As leituras são as do motor; as ações devolvem
/// <see cref="ResultadoDaAcao"/> (recusado = nada gravado, com a frase junto do campo).
/// </summary>
public interface IMesaNaTela
{
    Task<MesaDoDia> MesaAsync(DateOnly data, CancellationToken ct = default);

    /// <summary>Campos: Hora, Movimento, Observacao.</summary>
    Task<ResultadoDaAcao> RegistrarPresencaAsync(Guid profissionalId, MovimentoDoProfissional movimento, TimeOnly? hora, string? observacao, CancellationToken ct = default);

    /// <summary>A previsão (nada gravado) ou a recusa. Campos: Tipo, Minutos, SaiAs, Data.</summary>
    Task<PrevisaoNaTelaDoImprevisto> PreverImprevistoAsync(DadosDoImprevisto dados, CancellationToken ct = default);

    /// <summary>Campos: Tipo, Minutos, SaiAs, Motivo, Data. O Id do imprevisto volta em Id.</summary>
    Task<ResultadoDaAcao> RegistrarImprevistoAsync(DadosDoImprevisto dados, CancellationToken ct = default);

    /// <summary>Campo: Motivo.</summary>
    Task<ResultadoDaAcao> EncerrarImprevistoAsync(Guid imprevistoId, string? motivo, CancellationToken ct = default);

    Task<ResultadoDaAcao> AvisarAsync(AvisoEmLote aviso, CancellationToken ct = default);

    Task<ResultadoDaAcao> ManterAsync(Guid imprevistoId, IReadOnlyList<Guid> agendamentos, CancellationToken ct = default);

    Task<PropostaNaTela> ProporRemarcacaoAsync(PedidoDeRemarcacao pedido, CancellationToken ct = default);

    Task<ResultadoDaAcao> RemarcarEmLoteAsync(Guid imprevistoId, IReadOnlyList<RemarcacaoConfirmada> remarcacoes, CancellationToken ct = default);

    /// <summary>Campo: Motivo.</summary>
    Task<ResultadoDaAcao> CancelarEmLoteAsync(Guid imprevistoId, IReadOnlyList<Guid> agendamentos, string? motivo, CancellationToken ct = default);

    Task<ResumoDaPassagem> ResumoDaPassagemAsync(CancellationToken ct = default);

    /// <summary>Campo: Observacao.</summary>
    Task<ResultadoDaAcao> PassarTurnoAsync(string? observacao, Guid? substitui, CancellationToken ct = default);
}

public sealed record PrevisaoNaTelaDoImprevisto(ResultadoDaAcao Resultado, PrevisaoDoImprevisto? Previsao);

public sealed record PropostaNaTela(ResultadoDaAcao Resultado, IReadOnlyList<RemarcacaoNaTela> Propostas);
