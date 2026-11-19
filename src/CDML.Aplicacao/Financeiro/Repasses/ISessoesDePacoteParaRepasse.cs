using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Repasses;

/// <summary>Uma sessão de pacote realizada, como o repasse precisa ver.</summary>
/// <param name="ValorDaSessao">O que o paciente pagou pelo pacote ÷ sessões do pacote (líquido de desconto; centavo para baixo, sobra na 1ª).</param>
/// <param name="PacotePago">O dinheiro do pacote já entrou. Sem ele, a sessão não gera repasse (o repasse nasce do dinheiro recebido).</param>
public sealed record SessaoDePacoteParaRepasse(
    Guid ConsumoId,
    Guid AgendamentoId,
    Guid ProfissionalId,
    Guid PacienteId,
    DateOnly Data,
    string Pacote,
    string? CodigoDoProcedimento,
    TipoDeAgendamento? Tipo,
    decimal ValorDaSessao,
    bool PacotePago);

/// <summary>
/// A porta que o repasse lê para as sessões de pacote (quem implementa: a frente dos pacotes, branch particular/pacotes).
/// Sessão estornada ou devolvida ao pacote não vem. Enquanto ninguém registra a implementação real, vale a vazia
/// (<see cref="SemSessoesDePacote"/>): o repasse funciona sem pacotes e passa a vê-los sozinho quando a frente ligar a dela.
/// </summary>
public interface ISessoesDePacoteParaRepasse
{
    /// <summary>As sessões realizadas entre <paramref name="de"/> e <paramref name="ate"/> (inclusive), de um profissional ou de todos.</summary>
    Task<IReadOnlyList<SessaoDePacoteParaRepasse>> RealizadasAsync(DateOnly de, DateOnly ate, Guid? profissionalId, CancellationToken ct = default);
}

/// <summary>A implementação vazia: ainda não há pacotes ligados ao repasse.</summary>
public sealed class SemSessoesDePacote : ISessoesDePacoteParaRepasse
{
    public Task<IReadOnlyList<SessaoDePacoteParaRepasse>> RealizadasAsync(DateOnly de, DateOnly ate, Guid? profissionalId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<SessaoDePacoteParaRepasse>>([]);
}
