using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Contratos;

// Caixa simples (dono, 26/11/2026): a tela "Entradas e saídas" (recepcao/caixa). As leituras são as do motor
// (IServicoDasEntradasESaidas); a ação devolve ResultadoDaAcao com os campos "Valor", "Forma", "Motivo" e "Categoria".

public interface IEntradasESaidasNaTela
{
    Task<DiaDasEntradasESaidas> DiaAsync(FiltroDoDia filtro, CancellationToken ct = default);

    Task<IReadOnlyList<CategoriaDeSaida>> CategoriasDeSaidaAsync(CancellationToken ct = default);

    /// <summary>Campo vazio (nulo) vira o erro no próprio campo, sem chamar o motor. A chave (gerada ao abrir o formulário) nunca lança duas vezes.</summary>
    Task<ResultadoDaAcao> LancarSaidaAsync(decimal? valor, FormaNoBalcao? forma, string? motivo, Guid? categoriaId, Guid chave, CancellationToken ct = default);
}
