using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// As sugestões do lançamento na prévia. O banco da prévia guarda as contas pelo nome do credor e da categoria, então a
/// última conta é achada pelo nome; centro, forma e conta não ficam guardados e voltam nulos.
/// </summary>
public sealed class SugestoesDaPrevia(BancoDaPrevia b) : ISugestoesDoLancamento
{
    public async Task<SugestaoDoLancamento?> UltimaContaAsync(Guid contraparteId, bool aPagar, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var nome = b.Contrapartes.FirstOrDefault(c => c.Id == contraparteId)?.Nome;
            if (nome is null) return null;
            if (aPagar)
            {
                var conta = b.Contas.LastOrDefault(c => c.Credor == nome && c.Situacao != SituacaoDaConta.Estornada);
                if (conta is null) return null;
                var parcelas = b.Contas.Where(c => c.TituloId == conta.TituloId).ToList();
                var categoria = b.Categorias.FirstOrDefault(c => c.Ativa && c.Tipo == TipoDeCategoria.Despesa && c.Nome == conta.Categoria)?.Id;
                return new(conta.Vencimento, conta.Descricao, categoria, null, parcelas.Sum(p => p.Valor), parcelas.Count, null, null);
            }

            var titulo = b.Titulos.LastOrDefault(t => t.Devedor == nome && t.Situacao != SituacaoDoTitulo.Estornado);
            return titulo is null ? null : new(titulo.Vencimento, titulo.Descricao, null, null, titulo.Valor, 1, null, null);
        }
    }

    public async Task<IReadOnlyList<Guid>> RecentesAsync(bool aPagar, int quantas, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            // O que entrou por último está no fim da lista.
            var nomes = (aPagar ? b.Contas.Select(c => c.Credor) : b.Titulos.Select(t => t.Devedor)).Reverse().Distinct().Take(Math.Clamp(quantas, 0, 20)).ToList();
            return nomes.Select(n => b.Contrapartes.FirstOrDefault(c => c.Nome == n)?.Id).OfType<Guid>().ToList();
        }
    }
}
