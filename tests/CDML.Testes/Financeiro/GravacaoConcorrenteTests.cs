using CDML.Aplicacao.Financeiro.Dados;
using CDML.Infraestrutura.Persistencia;
using CDML.Infraestrutura.Persistencia.Financeiro;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace CDML.Testes.Financeiro;

/// <summary>
/// Deadlock e falha de serialização chegam de dois jeitos: direto (DbUpdateException) ou embrulhados pela estratégia de
/// execução do EF (InvalidOperationException), porque o Npgsql os marca como transitórios. Nos dois, quem salva recebe
/// GravacaoConcorrenteException, que é o que os serviços sabem repetir. O embrulhado escapava (visto no CI).
/// </summary>
public class GravacaoConcorrenteTests
{
    public static IEnumerable<object[]> Formas() =>
    [
        ["direto", PostgresErrorCodes.DeadlockDetected, false],
        ["embrulhado", PostgresErrorCodes.DeadlockDetected, true],
        ["serializacao-embrulhada", PostgresErrorCodes.SerializationFailure, true],
    ];

    [Theory]
    [MemberData(nameof(Formas))]
    public async Task Deadlock_vira_gravacao_concorrente(string caso, string estado, bool embrulhado)
    {
        await using var banco = new BancoCdml(new DbContextOptionsBuilder<BancoCdml>()
            .UseNpgsql("Host=desenho;Database=cdml")
            .AddInterceptors(new FalhaAoSalvar(estado, embrulhado))
            .Options);
        var dados = new DadosDoFinanceiroEf(banco);

        var salvar = () => dados.SalvarAsync();

        await salvar.Should().ThrowAsync<GravacaoConcorrenteException>(caso);
    }

    private sealed class FalhaAoSalvar(string estado, bool embrulhado) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var banco = new DbUpdateException("falha simulada", new PostgresException("simulado", "ERROR", "ERROR", estado));
            throw embrulhado ? new InvalidOperationException("An exception has been raised that is likely due to a transient failure.", banco) : banco;
        }
    }
}
