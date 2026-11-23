using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Telas.Consultorio.Evolucoes;

/// <summary>
/// Os kits por diagnóstico na tela (dono, 22/11/2026): a lista (com a busca por nome ou CID), salvar, arquivar e a trilha da
/// aplicação. Aplicar é da tela (preenche rascunhos); a regra de quem vê e edita é do motor (ServicoDosKits).
/// </summary>
public interface IKitsNaTela
{
    Task<IReadOnlyList<KitNaTela>> KitsAsync(string? busca = null, CancellationToken ct = default);

    Task<ResultadoDaAcao> SalvarAsync(Guid? kitId, DadosDoKit dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> ArquivarAsync(Guid kitId, CancellationToken ct = default);

    Task<ResultadoDaAcao> RegistrarAplicacaoAsync(Guid atendimentoId, Guid kitId, PartesDoKit partes, CancellationToken ct = default);

    /// <summary>Todos os erros do kit de uma vez, cada um no seu campo (o nome do campo da tela, em PascalCase).</summary>
    public static ResultadoDaAcao Traduzir(CDML.Aplicacao.Financeiro.Resultado r, string feito, Guid? id = null)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (r.Sucesso) return ResultadoDaAcao.Feito(feito, id);
        if (r.Erros.Count == 0) return CDML.Web.Ligacoes.Traducao.Acao(r, feito);
        return ResultadoDaAcao.Recusado("Nada foi gravado. Corrija os campos marcados.",
            r.Erros.GroupBy(e => char.ToUpperInvariant(e.Campo[0]) + e.Campo[1..]).ToDictionary(g => g.Key, g => g.First().Frase));
    }
}
