using CDML.Aplicacao.Financeiro;

namespace CDML.Aplicacao.Recepcao;

// v109 (dono, 03/12/2026: "precisa acrescentar procedimento"): o paciente já pagou a consulta e, no dia, quer fazer um
// procedimento a mais e pagar por ele. A recepção acrescenta na linha de hoje (chegou, em atendimento ou atendido, antes da saída);
// vira a conta do extra na hora e a linha mostra "Receber extra". A regra mora em ServicoDosProcedimentosNoBalcao, num lugar só.

/// <summary>
/// Um serviço de Serviços e preços que serve a este horário hoje, com o preço da tabela dele (a exceção do profissional vale).
/// <paramref name="Id"/> é o do serviço (tipo de atendimento) ou, no procedimento com código sem serviço, o do preço. Lista única em ordem
/// alfabética (Design e UX, v109: a recepção procura pelo nome; grupos pela natureza do tipo enganavam).
/// </summary>
public sealed record ProcedimentoParaAcrescentar(Guid Id, string? Codigo, string Descricao, decimal Valor);

/// <summary>Um procedimento já no atendimento (do médico ou da recepção), com quem pôs e se a recepção ainda pode tirar.</summary>
public sealed record ProcedimentoJaAcrescentado(Guid Id, string Descricao, int Quantidade, decimal Valor, string Por, DateTimeOffset Em, bool DaRecepcao,
    string? MotivoDoValor, bool PodeTirar);

/// <summary>O que o pop-out "Acrescentar procedimento" precisa.</summary>
/// <param name="Bloqueio">Por que não se acrescenta agora (outro dia, já saiu, extra já recebido); nulo quando pode.</param>
/// <param name="PodeMudarValor">Tem a permissão de cobrar fora da tabela (ou de ajustar o valor do atendimento).</param>
/// <param name="ExtraEmAberto">O que está a receber na conta do extra agora; nulo sem conta do extra.</param>
public sealed record AcrescimoNaTela(Guid AgendamentoId, string Paciente, string Profissional, bool Convenio, string Tabela, string? Bloqueio, bool PodeMudarValor,
    IReadOnlyList<ProcedimentoParaAcrescentar> Opcoes, IReadOnlyList<ProcedimentoJaAcrescentado> Feitos, decimal? ExtraEmAberto,
    decimal ADevolverAoPaciente = 0m);

/// <summary>O pedido de acrescentar (a opção pelo Id). <paramref name="ValorUnitario"/> nulo: o da tabela; diferente dele pede o motivo e a permissão.</summary>
public sealed record AcrescimoInformado(Guid AgendamentoId, Guid OpcaoId, int Quantidade, decimal? ValorUnitario = null, string? Motivo = null);

public interface IServicoDosProcedimentosNoBalcao
{
    /// <summary>Recepcao.ReceberNoBalcao. O pop-out: as opções da tabela do horário, o que já está no atendimento e o bloqueio; nulo: não existe.</summary>
    Task<AcrescimoNaTela?> PrepararAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.ReceberNoBalcao. Acrescenta o procedimento e lança na conta do extra no MESMO salvar (cria, ou soma na que ainda não
    /// tem pagamento), com a trilha. Devolve o que fica a receber no extra. Campos de erro: "procedimento", "quantidade", "valor", "motivo".
    /// </summary>
    Task<Resultado<decimal>> AcrescentarAsync(AcrescimoInformado pedido, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.ReceberNoBalcao. Tira o que a recepção acrescentou, com o motivo, antes de receber: a conta do extra desce (ou é
    /// cancelada, se ficar sem nada). Depois de recebido, só por estorno. Campos de erro: "procedimento", "motivo".
    /// </summary>
    Task<Resultado> TirarAsync(Guid agendamentoId, Guid procedimentoId, string? motivo, CancellationToken ct = default);
}
