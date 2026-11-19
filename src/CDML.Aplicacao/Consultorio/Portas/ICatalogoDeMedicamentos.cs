using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Consultorio.Portas;

/// <summary>
/// A base de medicamentos para a busca na receita. O destino é a lista DCB pública da ANVISA (arquivo embutido, sem rede); até
/// ela entrar, vale o <see cref="CatalogoDeMedicamentosInicial"/>. Só ajuda a escrever: o texto livre na receita continua valendo.
/// </summary>
public interface ICatalogoDeMedicamentos
{
    IReadOnlyList<MedicamentoNaBusca> Buscar(string termo, int limite);
}

/// <summary>
/// Um catálogo inicial pequeno, com nomes genéricos comuns (denominação genérica, sem marca nem fabricante). Substituído pela DCB
/// quando o arquivo da ANVISA entrar (ver a descrição do PR).
/// </summary>
public sealed class CatalogoDeMedicamentosInicial : ICatalogoDeMedicamentos
{
    private static readonly MedicamentoNaBusca[] Itens =
    [
        new("ini-001", "Dipirona", "500 mg comprimido", "dipirona monoidratada"),
        new("ini-002", "Paracetamol", "750 mg comprimido", "paracetamol"),
        new("ini-003", "Ibuprofeno", "600 mg comprimido", "ibuprofeno"),
        new("ini-004", "Amoxicilina", "500 mg cápsula", "amoxicilina"),
        new("ini-005", "Amoxicilina + clavulanato", "875 mg + 125 mg comprimido", "amoxicilina; clavulanato de potássio"),
        new("ini-006", "Azitromicina", "500 mg comprimido", "azitromicina"),
        new("ini-007", "Cefalexina", "500 mg cápsula", "cefalexina"),
        new("ini-008", "Losartana", "50 mg comprimido", "losartana potássica"),
        new("ini-009", "Hidroclorotiazida", "25 mg comprimido", "hidroclorotiazida"),
        new("ini-010", "Metformina", "850 mg comprimido", "cloridrato de metformina"),
        new("ini-011", "Omeprazol", "20 mg cápsula", "omeprazol"),
        new("ini-012", "Loratadina", "10 mg comprimido", "loratadina"),
        new("ini-013", "Prednisona", "20 mg comprimido", "prednisona"),
        new("ini-014", "Sinvastatina", "20 mg comprimido", "sinvastatina"),
        new("ini-015", "Salbutamol", "100 mcg aerossol", "sulfato de salbutamol"),
        new("ini-016", "Cloreto de sódio 0,9%", "solução nasal", "cloreto de sódio"),
    ];

    public IReadOnlyList<MedicamentoNaBusca> Buscar(string termo, int limite)
    {
        var t = RegrasDaAlergia.SemAcento((termo ?? string.Empty).Trim().ToLowerInvariant());
        if (t.Length < 2)
        {
            return [];
        }

        return Itens
            .Select(m => (m, nome: RegrasDaAlergia.SemAcento(m.Nome.ToLowerInvariant()), ativo: RegrasDaAlergia.SemAcento((m.PrincipioAtivo ?? string.Empty).ToLowerInvariant())))
            .Where(x => x.nome.Contains(t, StringComparison.Ordinal) || x.ativo.Contains(t, StringComparison.Ordinal))
            .OrderBy(x => x.nome.StartsWith(t, StringComparison.Ordinal) ? 0 : 1).ThenBy(x => x.nome, StringComparer.Ordinal)
            .Take(Math.Clamp(limite, 1, 50)).Select(x => x.m).ToList();
    }
}
