using CDML.Dominio.Cobranca;

namespace CDML.Aplicacao.Cobranca.Portas;

/// <summary>
/// O que a régua precisa do núcleo financeiro. Implementada pelo Motor Financeiro (ligada por quem
/// integra); a régua nunca lê as tabelas do financeiro direto. Nos testes, um falso.
/// </summary>
public interface ILeituraDeTitulosParaCobranca
{
    /// <summary>
    /// Parcelas com saldo em aberto e vencimento até <paramref name="vencendoAte"/> (inclusive),
    /// de particular e de convênio, com o devedor (responsável financeiro), o contato dele e as
    /// autorizações de comunicação (LGPD). Inclui as já vencidas, de qualquer data.
    /// </summary>
    Task<IReadOnlyList<ParcelaParaCobranca>> ParcelasEmAbertoAsync(DateOnly vencendoAte, CancellationToken ct = default);

    /// <summary>
    /// Situação atual das parcelas pedidas (paga, cancelada, renegociada ou em aberto), com o dia
    /// da quitação e o valor recebido. Parcela desconhecida simplesmente não volta. É o "evento"
    /// parcela paga em forma de consulta: a régua confere antes de cada entrega e para sozinha.
    /// </summary>
    Task<IReadOnlyList<SituacaoAtualDaParcela>> SituacaoDasParcelasAsync(IReadOnlyCollection<Guid> parcelas, CancellationToken ct = default);
}

/// <summary>Dados da clínica que entram na mensagem e no PIX.</summary>
/// <param name="ChavePix">Nula quando a clínica não cadastrou chave: a mensagem diz para falar com a clínica.</param>
/// <param name="NomeDoRecebedorPix">Até 25 caracteres, sem acento (padrão do Banco Central).</param>
/// <param name="CidadePix">Até 15 caracteres, sem acento.</param>
public sealed record DadosDaClinicaParaCobranca(
    string Nome,
    string Telefone,
    string? ChavePix,
    string? NomeDoRecebedorPix,
    string? CidadePix);

/// <summary>Nome, telefone e chave PIX da clínica, do cadastro da clínica. Implementada por quem integra.</summary>
public interface IDadosDaClinicaParaCobranca
{
    Task<DadosDaClinicaParaCobranca> ObterAsync(CancellationToken ct = default);
}
