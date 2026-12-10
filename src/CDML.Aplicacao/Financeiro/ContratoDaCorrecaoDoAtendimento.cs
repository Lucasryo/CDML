namespace CDML.Aplicacao.Financeiro;

/// <summary>
/// v118 (A1): a correção de um horário lançado com o médico ou o paciente errado. Quem corrige (a parte clínica) diz o "de" e o
/// "para"; o dinheiro responde por <see cref="IContaNaCorrecaoDoAtendimento"/>.
/// </summary>
public sealed record CorrecaoDoAtendimento(Guid AgendamentoId, Guid ProfissionalDe, Guid ProfissionalPara, Guid PacienteDe, Guid PacientePara, string Motivo);

/// <summary>O que a correção faz na conta. Com <see cref="Bloqueio"/>, a tela mostra a frase e nada se grava.</summary>
public sealed record EfeitoNaConta(decimal Pago, decimal? ValorDe, decimal? ValorPara, decimal AReceber, decimal ADevolver, string? AvisoDoRepasse,
    string? AvisoDoRecibo, string? Bloqueio);

/// <summary>A parte do dinheiro na correção do atendimento.</summary>
public interface IContaNaCorrecaoDoAtendimento
{
    /// <summary>Só lê: nada grava.</summary>
    Task<EfeitoNaConta> PreverAsync(CorrecaoDoAtendimento c, CancellationToken ct = default);

    /// <summary>
    /// Marca as mudanças no mesmo <see cref="Dados.IDadosDoFinanceiro"/> e não salva: quem chama salva uma vez só, com a trilha do
    /// ato. Chamar antes de mudar o agendamento (ele ainda com o médico e o paciente antigos).
    /// </summary>
    Task<EfeitoNaConta> AplicarAsync(CorrecaoDoAtendimento c, CancellationToken ct = default);
}
