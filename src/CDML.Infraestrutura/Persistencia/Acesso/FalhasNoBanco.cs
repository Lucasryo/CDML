using CDML.Aplicacao.Portal;
using CDML.Dominio.Portal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;

namespace CDML.Infraestrutura.Persistencia.Acesso;

/// <summary>
/// O contador de senhas erradas do portal do paciente, no banco e atômico (pentest 20/11), como o da equipe em
/// <see cref="RepositorioDeAcesso.RegistrarFalhaAsync"/>.
/// </summary>
public sealed class FalhasNoBanco(BancoCdml banco) : IContadorDeFalhasDoPortal
{
    /// <summary>O fim do bloqueio em UTC e com a precisão do PostgreSQL (microssegundo), para comparar com o que voltou do banco.</summary>
    public static DateTimeOffset FimDoBloqueio(DateTimeOffset agora, TimeSpan duracao)
    {
        var ate = (agora + duracao).ToUniversalTime();
        return new DateTimeOffset(ate.Ticks - (ate.Ticks % 10), TimeSpan.Zero);
    }

    public async Task<bool> RegistrarFalhaAsync(AcessoDoPaciente acesso, DateTimeOffset agora, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(acesso);
        var bloqueou = await SomarAsync<AcessoDoPaciente>(banco, acesso.Id,
            FimDoBloqueio(agora, AcessoDoPaciente.DuracaoDoBloqueio), AcessoDoPaciente.TentativasAntesDoBloqueio, ct);
        await banco.Entry(acesso).ReloadAsync(ct);
        return bloqueou;
    }

    /// <summary>
    /// Um UPDATE só, com RETURNING: o PostgreSQL trava a linha e cada pedido simultâneo soma sobre o valor já gravado pelo outro.
    /// Na falha que chega ao limite, o contador volta a zero e o bloqueio começa; só ESSA falha devolve verdadeiro (nenhuma soma
    /// devolve zero de outro jeito). Tabela e colunas vêm do modelo do EF (Id, FalhasSeguidas e BloqueadoAte da entidade).
    /// </summary>
    internal static async Task<bool> SomarAsync<T>(BancoCdml banco, Guid id, DateTimeOffset ate, int limite, CancellationToken ct)
        where T : class
    {
        var entidade = banco.Model.FindEntityType(typeof(T)) ?? throw new InvalidOperationException($"{typeof(T).Name} fora do modelo.");
        var nomeDaTabela = entidade.GetTableName()!;
        var tabela = StoreObjectIdentifier.Table(nomeDaTabela, entidade.GetSchema());
        string Coluna(string propriedade) => "\"" + entidade.FindProperty(propriedade)!.GetColumnName(tabela) + "\"";
        var onde = (entidade.GetSchema() is { } esquema ? $"\"{esquema}\"." : string.Empty) + $"\"{nomeDaTabela}\"";
        var falhas = Coluna("FalhasSeguidas");
        var sql = $"UPDATE {onde} SET {falhas} = CASE WHEN {falhas} + 1 >= @limite THEN 0 ELSE {falhas} + 1 END, " +
                  $"{Coluna("BloqueadoAte")} = CASE WHEN {falhas} + 1 >= @limite THEN @ate ELSE {Coluna("BloqueadoAte")} END " +
                  $"WHERE {Coluna("Id")} = @id RETURNING {falhas} = 0 AS \"Value\"";
        var linhas = await banco.Database.SqlQueryRaw<bool>(sql,
            new NpgsqlParameter("limite", limite), new NpgsqlParameter("ate", ate), new NpgsqlParameter("id", id)).ToListAsync(ct);
        return linhas is [true];
    }
}
