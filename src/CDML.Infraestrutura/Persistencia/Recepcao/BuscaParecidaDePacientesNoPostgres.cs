using System.Globalization;
using System.Text;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao.BuscaParecida;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Recepcao;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;

namespace CDML.Infraestrutura.Persistencia.Recepcao;

/// <summary>
/// Se o banco tem as extensões da busca parecida (pg_trgm e unaccent). Uma por instalação (singleton): a resposta "tem" vale para
/// sempre; a resposta "não tem" é conferida de novo depois de alguns minutos (a extensão pode ser criada com o sistema no ar).
/// </summary>
public sealed class ExtensoesDaBuscaParecida(IRelogio relogio)
{
    private static readonly TimeSpan ConferirDeNovoEm = TimeSpan.FromMinutes(5);
    private readonly object _trava = new();
    private bool _tem;
    private DateTimeOffset? _conferidoEm;

    /// <summary>Nulo: ainda não se sabe (ou está na hora de conferir de novo).</summary>
    public bool? Tem
    {
        get
        {
            lock (_trava)
            {
                return _tem ? true : _conferidoEm is { } em && relogio.Agora - em < ConferirDeNovoEm ? false : null;
            }
        }
    }

    public void Anotar(bool tem)
    {
        lock (_trava)
        {
            _tem = tem;
            _conferidoEm = relogio.Agora;
        }
    }
}

/// <summary>
/// v113: os pacientes de nome parecido, pela semelhança de trigramas do PostgreSQL. Cada palavra digitada tem de se parecer
/// (<see cref="RegraDaBuscaParecida.Limiar"/>) com um trecho do nome civil OU do nome social, comparados sem acento, em minúsculas e
/// com as letras que soam igual trocadas (a mesma conta de <see cref="RegraDaBuscaParecida.Normalizar"/>). Uma consulta só, sem
/// índice: o cadastro de uma clínica (milhares de nomes) é lido inteiro em poucos milissegundos (medido com 4 mil fictícios).
/// Banco sem as extensões, ou que recusa a consulta: vazio, sem erro (a busca de sempre continua).
/// </summary>
public sealed class BuscaParecidaDePacientesNoPostgres(BancoCdml banco, ExtensoesDaBuscaParecida extensoes) : IBuscaParecidaDePacientes
{
    public async Task<IReadOnlyList<Guid>> ParecidosAsync(PedidoDeParecidos pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (pedido.Palavras.Count == 0 || pedido.Limite <= 0)
        {
            return [];
        }

        try
        {
            if (extensoes.Tem is not { } tem)
            {
                var quantas = await banco.Database.SqlQueryRaw<int>(
                    "SELECT count(*)::int AS \"Value\" FROM pg_extension WHERE extname IN ('pg_trgm', 'unaccent')").ToListAsync(ct).ConfigureAwait(false);
                tem = quantas is [2];
                extensoes.Anotar(tem);
            }

            if (!tem)
            {
                return [];
            }

            var (sql, parametros) = Consulta(pedido);
            return await banco.Database.SqlQueryRaw<Guid>(sql, parametros).ToListAsync(ct).ConfigureAwait(false);
        }
        catch (PostgresException)
        {
            // A extensão saiu, ou o banco recusou a função: a busca parecida some até a próxima conferência; a de sempre continua.
            extensoes.Anotar(false);
            return [];
        }
    }

    private (string Sql, object[] Parametros) Consulta(PedidoDeParecidos pedido)
    {
        var c = Tabela<Contraparte>();
        var f = Tabela<Paciente>();
        var parametros = new List<object> { new NpgsqlParameter("limiar", RegraDaBuscaParecida.Limiar), new NpgsqlParameter("limite", pedido.Limite), new NpgsqlParameter("tipo", (int)TipoDeContraparte.Paciente) };
        string Limpo(string coluna) => $"translate(unaccent(lower({coluna})), '{RegraDaBuscaParecida.LetrasTrocadas}', '{RegraDaBuscaParecida.LetrasNoLugar}')";
        var (casaNoNome, casaNoSocial, notaDoNome, notaDoSocial) = (new StringBuilder(), new StringBuilder(), new StringBuilder(), new StringBuilder());
        for (var i = 0; i < pedido.Palavras.Count; i++)
        {
            var p = "@p" + i.ToString(CultureInfo.InvariantCulture);
            parametros.Add(new NpgsqlParameter("p" + i.ToString(CultureInfo.InvariantCulture), pedido.Palavras[i]));
            var e = i == 0 ? string.Empty : " AND ";
            var mais = i == 0 ? string.Empty : " + ";
            casaNoNome.Append(e).Append(CultureInfo.InvariantCulture, $"word_similarity({p}, x.n) >= @limiar");
            casaNoSocial.Append(e).Append(CultureInfo.InvariantCulture, $"word_similarity({p}, x.s) >= @limiar");
            notaDoNome.Append(mais).Append(CultureInfo.InvariantCulture, $"word_similarity({p}, x.n)");
            notaDoSocial.Append(mais).Append(CultureInfo.InvariantCulture, $"word_similarity({p}, x.s)");
        }

        var onde = new StringBuilder().Append(CultureInfo.InvariantCulture, $"c.{c.Coluna(nameof(Contraparte.Tipo))} = @tipo");
        if (pedido.SoAtivos) onde.Append(CultureInfo.InvariantCulture, $" AND c.{c.Coluna(nameof(Contraparte.Ativa))}");
        if (pedido.Nascimento is { } nascimento)
        {
            onde.Append(CultureInfo.InvariantCulture, $" AND f.{f.Coluna(nameof(Paciente.DataDeNascimento))} = @nascimento");
            parametros.Add(new NpgsqlParameter("nascimento", nascimento));
        }

        if (pedido.Ignorar is { } ignorar)
        {
            onde.Append(CultureInfo.InvariantCulture, $" AND c.{c.Coluna(nameof(Contraparte.Id))} <> @ignorar");
            parametros.Add(new NpgsqlParameter("ignorar", ignorar));
        }

        var sql = $"SELECT x.id AS \"Value\" FROM (SELECT c.{c.Coluna(nameof(Contraparte.Id))} AS id, c.{c.Coluna(nameof(Contraparte.Nome))} AS nome, " +
                  $"{Limpo($"c.{c.Coluna(nameof(Contraparte.Nome))}")} AS n, {Limpo($"coalesce(f.{f.Coluna(nameof(Paciente.NomeSocial))}, '')")} AS s " +
                  $"FROM {c.Nome} c LEFT JOIN {f.Nome} f ON f.{f.Coluna(nameof(Paciente.Id))} = c.{c.Coluna(nameof(Contraparte.Id))} WHERE {onde}) x " +
                  $"WHERE ({casaNoNome}) OR (x.s <> '' AND {casaNoSocial}) " +
                  $"ORDER BY GREATEST({notaDoNome}, CASE WHEN x.s <> '' THEN {notaDoSocial} ELSE 0 END) DESC, x.nome, x.id LIMIT @limite";
        return (sql, parametros.ToArray());
    }

    /// <summary>A tabela e as colunas vêm do modelo do EF (nada de nome escrito à mão).</summary>
    private (string Nome, Func<string, string> Coluna) Tabela<T>()
        where T : class
    {
        var entidade = banco.Model.FindEntityType(typeof(T)) ?? throw new InvalidOperationException($"{typeof(T).Name} fora do modelo.");
        var nome = entidade.GetTableName()!;
        var tabela = StoreObjectIdentifier.Table(nome, entidade.GetSchema());
        return ((entidade.GetSchema() is { } esquema ? $"\"{esquema}\"." : string.Empty) + $"\"{nome}\"",
            propriedade => "\"" + entidade.FindProperty(propriedade)!.GetColumnName(tabela) + "\"");
    }
}
