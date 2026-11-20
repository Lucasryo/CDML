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

/// <summary>Um mês na lista de meses: aberto ou fechado, e por quem e quando. Reaberto: quem reabriu, quando e por quê (G16).</summary>
public sealed record MesNaTela(int Ano, int Mes, bool Fechado, string? FechadoPor, DateTimeOffset? FechadoEm,
    string? ReabertoPor = null, DateTimeOffset? ReabertoEm = null, string? MotivoDaReabertura = null)
{
    public bool Reaberto => !Fechado && ReabertoEm is not null;
}

public interface IFechamentoDoMes
{
    /// <summary>Os últimos 12 meses, do mais recente ao mais antigo.</summary>
    Task<IReadOnlyList<MesNaTela>> MesesAsync(CancellationToken ct = default);
    Task<FechamentoDoMes> LerAsync(int ano, int mes, CancellationToken ct = default);
    Task<ResultadoDaAcao> FecharAsync(int ano, int mes, CancellationToken ct = default);
    Task<ResultadoDaAcao> ReabrirAsync(int ano, int mes, string? motivo, CancellationToken ct = default);
    Task<ArquivoGerado> PacoteDoContadorAsync(int ano, int mes, CancellationToken ct = default);
}
