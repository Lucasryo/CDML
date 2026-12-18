using CDML.Aplicacao.Analise.Gestao;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Gestao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>
/// v122, Gestão › Resultado e projeção. Mora aqui para ler o que já existe (regra 13 do CLAUDE.md, uma regra, um lugar):
/// <list type="bullet">
/// <item>Recebido = o "Entrou" do Início, dos Indicadores e do Fluxo de caixa (<see cref="BaseDeLeitura.EntrouNoPeriodo"/>).</item>
/// <item>Saiu = o "Saiu" do Fluxo de caixa (<see cref="BaseDeLeitura.Saidas"/> sem transferências). Dele, os repasses são as saídas
/// que pagaram uma conta gerada por um fechamento de repasse (<see cref="FechamentoDeRepasse.TituloId"/>); o resto são as contas pagas.</item>
/// <item>A projeção é a leitura dia a dia do "Mês que vem aí" (<see cref="ProjetarAsync"/>), com o saldo acumulado e "se todos vierem".</item>
/// </list>
/// Só leitura. Pede Gestão › ver o resultado e, nas leituras de origem, Financeiro.Ver.
/// </summary>
public sealed partial class CentralDeRelatorios : IResultadoEProjecao
{
    private const string SemCategoria = "Sem categoria";

    public async Task<ResultadoDaGestao> ResultadoAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaGestao.VerResultado);
        ExigirLeitura(PermissoesDoFinanceiro.Ver);
        RegrasDaGestao.ConferirPeriodo(inicio, fim);
        var (deAntes, ateAntes) = RegrasDaGestao.Anterior(inicio, fim);
        var atual = await ResultadoDoPeriodoAsync(inicio, fim, ct).ConfigureAwait(false);
        var anterior = await ResultadoDoPeriodoAsync(deAntes, ateAntes, ct).ConfigureAwait(false);
        return new ResultadoDaGestao(atual, anterior);
    }

    public async Task<ProjecaoDeCaixa> ProjecaoAsync(int dias, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaGestao.VerResultado);
        ExigirLeitura(PermissoesDoFinanceiro.Ver);
        RegrasDaGestao.ConferirHorizonte(dias);
        var projetado = await ProjetarAsync(dias, ct).ConfigureAwait(false);
        return new ProjecaoDeCaixa(Hoje, dias, projetado.Caixa.SaldoHoje, projetado.Caixa.VencidoAReceber, projetado.Horarios.Count(h => h.Valor is null),
            RegrasDaGestao.Projetar(projetado.Caixa.SaldoHoje, projetado.Dias));
    }

    private async Task<ResultadoDoPeriodo> ResultadoDoPeriodoAsync(DateOnly inicio, DateOnly fim, CancellationToken ct)
    {
        // Duas leituras, as mesmas regras do Fluxo: o que entrou e o que saiu (sem transferências), com a conta e a categoria.
        var entrou = await Dados.ListarAsync(BaseDeLeitura.EntrouNoPeriodo(Dados.Ler<Movimento>(), inicio, fim)
            .Select(m => new { m.Valor, m.TituloId, m.CategoriaId }), ct).ConfigureAwait(false);
        var saiu = await Dados.ListarAsync(BaseDeLeitura.Saidas(BaseDeLeitura.SemTransferencias(Dados.Ler<Movimento>().Where(m => m.Data >= inicio && m.Data <= fim)))
            .Select(m => new { m.Valor, m.TituloId, m.CategoriaId }), ct).ConfigureAwait(false);

        var titulos = entrou.Select(m => m.TituloId).Concat(saiu.Select(m => m.TituloId)).Where(t => t != null).Select(t => t!.Value).Distinct().ToList();
        var categoriaDoTitulo = titulos.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => titulos.Contains(t.Id)).Select(t => new { t.Id, t.CategoriaId }), ct)
            .ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.CategoriaId);
        var repassePorTitulo = titulos.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<FechamentoDeRepasse>().Where(f => titulos.Contains(f.TituloId))
            .Select(f => new { f.TituloId, f.ProfissionalId }), ct).ConfigureAwait(false)).GroupBy(f => f.TituloId).ToDictionary(g => g.Key, g => g.First().ProfissionalId);
        var categorias = (await Dados.ListarAsync(Dados.Ler<Categoria>().Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Nome);
        var nomes = await NomesDosProfissionaisAsync(repassePorTitulo.Values, ct).ConfigureAwait(false);

        string Categoria(Guid? categoriaId, Guid? tituloId)
        {
            var id = categoriaId ?? (tituloId is { } t && categoriaDoTitulo.TryGetValue(t, out var c) ? c : (Guid?)null);
            return id is { } i && categorias.TryGetValue(i, out var nome) ? nome : SemCategoria;
        }

        bool DeRepasse(Guid? tituloId) => tituloId is { } t && repassePorTitulo.ContainsKey(t);
        // A saída tem valor negativo (e o estorno de uma saída, positivo): o "Saiu" é o oposto da soma, como no Fluxo.
        var repasses = saiu.Where(m => DeRepasse(m.TituloId)).ToList();
        var contas = saiu.Where(m => !DeRepasse(m.TituloId)).ToList();
        return new ResultadoDoPeriodo(inicio, fim, entrou.Sum(m => m.Valor), -repasses.Sum(m => m.Valor), -contas.Sum(m => m.Valor),
            Partes(entrou.Select(m => (Categoria(m.CategoriaId, m.TituloId), m.Valor))),
            Partes(repasses.Select(m => (nomes.GetValueOrDefault(repassePorTitulo[m.TituloId!.Value], "Profissional"), -m.Valor))),
            Partes(contas.Select(m => (Categoria(m.CategoriaId, m.TituloId), -m.Valor))));
    }

    /// <summary>Soma por nome, o maior primeiro (empate pelo nome); a parte que somou zero sai.</summary>
    private static IReadOnlyList<ParteDoResultado> Partes(IEnumerable<(string Nome, decimal Valor)> itens) =>
        [.. itens.GroupBy(i => i.Nome).Select(g => new ParteDoResultado(g.Key, g.Sum(i => i.Valor))).Where(p => p.Valor != 0)
            .OrderByDescending(p => p.Valor).ThenBy(p => p.Nome, StringComparer.Create(PtBr, true))];
}
