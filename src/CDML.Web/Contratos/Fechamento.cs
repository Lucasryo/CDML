namespace CDML.Web.Contratos;

public sealed record ItemDoFechamento(string Texto, bool Pronto, string? Pendencia, string? Href);

public enum EstadoDoMes
{
    Aberto,
    Fechado
}

/// <summary>O fechamento do mês: o que falta conferir, quem fechou e quando. Fechado, nada do mês muda sem reabrir com motivo.</summary>
public sealed record FechamentoDoMes(int Ano, int Mes, EstadoDoMes Estado, IReadOnlyList<ItemDoFechamento> Itens, string? FechadoPor, DateTimeOffset? FechadoEm,
    IReadOnlyList<string> ConteudoDoPacote);

public interface IFechamentoDoMes
{
    Task<FechamentoDoMes> LerAsync(int ano, int mes, CancellationToken ct = default);
    Task<ResultadoDaAcao> FecharAsync(int ano, int mes, CancellationToken ct = default);
    Task<ResultadoDaAcao> ReabrirAsync(int ano, int mes, string? motivo, CancellationToken ct = default);
    Task<ArquivoGerado> PacoteDoContadorAsync(int ano, int mes, CancellationToken ct = default);
}
