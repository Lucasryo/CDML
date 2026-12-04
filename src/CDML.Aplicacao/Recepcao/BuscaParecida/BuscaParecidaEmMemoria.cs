using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.BuscaParecida;

/// <summary>
/// A busca parecida SEM banco, para a prévia (dados em memória) e para os testes de tela: a mesma ideia do PostgreSQL (trigramas de
/// cada palavra, sem acento e com as letras que soam igual trocadas), calculada aqui. É uma aproximação da conta do banco, boa
/// para demonstrar e para a tela; a regra de produção é a do PostgreSQL (BuscaParecidaDePacientesNoPostgres).
/// </summary>
public sealed class BuscaParecidaEmMemoria(IDadosDoFinanceiro dados) : IBuscaParecidaDePacientes
{
    public async Task<IReadOnlyList<Guid>> ParecidosAsync(PedidoDeParecidos pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (pedido.Palavras.Count == 0 || pedido.Limite <= 0)
        {
            return [];
        }

        var pessoas = await dados.ListarAsync(dados.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente && (!pedido.SoAtivos || c.Ativa)), ct).ConfigureAwait(false);
        var fichas = (await dados.ListarAsync(dados.Ler<Paciente>(), ct).ConfigureAwait(false)).ToDictionary(f => f.Id);
        return pessoas
            .Where(c => pedido.Ignorar != c.Id && (pedido.Nascimento is null || (fichas.TryGetValue(c.Id, out var f) && f.DataDeNascimento == pedido.Nascimento)))
            .Select(c => (c.Id, c.Nome, Nota: Math.Max(Nota(pedido.Palavras, c.Nome), Nota(pedido.Palavras, fichas.GetValueOrDefault(c.Id)?.NomeSocial))))
            .Where(x => x.Nota > 0).OrderByDescending(x => x.Nota).ThenBy(x => x.Nome, StringComparer.Ordinal).ThenBy(x => x.Id)
            .Take(pedido.Limite).Select(x => x.Id).ToList();
    }

    /// <summary>A soma da semelhança de cada palavra com a palavra mais parecida do nome; zero se alguma palavra não se parece com nenhuma.</summary>
    public static double Nota(IReadOnlyList<string> palavras, string? nome)
    {
        ArgumentNullException.ThrowIfNull(palavras);
        if (string.IsNullOrWhiteSpace(nome))
        {
            return 0;
        }

        var doNome = RegraDaBuscaParecida.Normalizar(nome).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Trigramas).ToList();
        var soma = 0d;
        foreach (var palavra in palavras)
        {
            var t = Trigramas(palavra);
            var melhor = doNome.Count == 0 ? 0 : doNome.Max(n => (double)t.Count(n.Contains) / t.Count);
            if (melhor < RegraDaBuscaParecida.LimiarEmMemoria)
            {
                return 0;
            }

            soma += melhor;
        }

        return soma;
    }

    private static HashSet<string> Trigramas(string palavra)
    {
        var p = "  " + palavra + " ";
        return Enumerable.Range(0, p.Length - 2).Select(i => p.Substring(i, 3)).ToHashSet(StringComparer.Ordinal);
    }
}
