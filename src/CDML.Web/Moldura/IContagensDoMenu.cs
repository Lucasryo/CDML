namespace CDML.Web.Moldura;

/// <summary>
/// Quantas coisas pedem ação em cada área do menu (contas vencidas, linhas sem par…). A contagem vem
/// da camada de aplicação; o menu só a desenha. Falha na leitura = menu sem número, nunca menu quebrado.
/// </summary>
public interface IContagensDoMenu
{
    Task<IReadOnlyDictionary<string, int>> LerAsync(CancellationToken ct = default);
}
