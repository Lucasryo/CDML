namespace CDML.Web.Contratos;

/// <summary>O e-mail de envio (régua, recibo). Não configurado diz o que falta, nunca "falhou".</summary>
public sealed record EstadoDoEmail(bool Configurado, string? Remetente, IReadOnlyList<string> Faltando);

public sealed record ChavePixDaClinica(string? Chave, string? NomeDoRecebedor, string? Cidade);

public sealed record FeriadoMunicipal(Guid Id, DateOnly Data, string Nome);

public sealed record ConfiguracoesDeIntegracao(EstadoDoEmail Email, ChavePixDaClinica Pix, IReadOnlyList<FeriadoMunicipal> Feriados, string Municipio);

public interface IIntegracoesDaClinica
{
    Task<ConfiguracoesDeIntegracao> LerAsync(CancellationToken ct = default);
    Task<ResultadoDaAcao> SalvarPixAsync(ChavePixDaClinica pix, CancellationToken ct = default);
    Task<ResultadoDaAcao> AdicionarFeriadoAsync(DateOnly? data, string? nome, CancellationToken ct = default);
    Task<ResultadoDaAcao> RemoverFeriadoAsync(Guid id, CancellationToken ct = default);
}
