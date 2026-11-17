namespace CDML.Aplicacao.Recepcao.Recibos;

/// <summary>Um pagamento do particular que o paciente fez (já descontado o desconto; estorno não entra).</summary>
/// <param name="Comprovante">O número do comprovante do balcão (2026-000042).</param>
public sealed record PagamentoDoParticular(DateOnly Data, Guid ProfissionalId, string Referente, decimal Valor, string Comprovante);

/// <summary>
/// A porta pela qual o recibo anual lê o que o paciente pagou no particular (recepção v8). A recepção só LÊ: o financeiro não muda.
/// A implementação de hoje lê os recebimentos do balcão (<see cref="LeituraDosPagamentosPeloBalcao"/>); quando o particular
/// pago fora do balcão (baixa em Contas a receber) precisar entrar, outra implementação desta porta o junta, sem mexer na tela.
/// </summary>
public interface ILeituraDosPagamentosDoParticular
{
    Task<IReadOnlyList<PagamentoDoParticular>> DoPacienteNoAnoAsync(Guid pacienteId, int ano, CancellationToken ct = default);
}
