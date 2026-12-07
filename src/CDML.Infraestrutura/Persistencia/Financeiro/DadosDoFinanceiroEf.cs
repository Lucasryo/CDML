using CDML.Aplicacao.Financeiro.Dados;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

/// <summary>A porta de dados do financeiro sobre o <see cref="BancoCdml"/> (EF Core + PostgreSQL).</summary>
public sealed class DadosDoFinanceiroEf(BancoCdml banco, LeiturasDaClinica? leituras = null) : IDadosDoFinanceiro
{
    public LeiturasDaClinica? Leituras => leituras;

    public IQueryable<T> Consultar<T>()
        where T : class => banco.Set<T>();

    public IQueryable<T> Ler<T>()
        where T : class => banco.Set<T>().AsNoTracking();

    public void Adicionar<T>(T entidade)
        where T : class => banco.Set<T>().Add(entidade);

    public IReadOnlyList<T> Pendentes<T>()
        where T : class => banco.ChangeTracker.Entries<T>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToList();

    public void Remover<T>(T entidade)
        where T : class => banco.Set<T>().Remove(entidade);

    public Task<List<T>> ListarAsync<T>(IQueryable<T> consulta, CancellationToken ct = default) => consulta.ToListAsync(ct);

    public Task<T?> PrimeiroAsync<T>(IQueryable<T> consulta, CancellationToken ct = default) => consulta.FirstOrDefaultAsync(ct);

    public Task<int> ContarAsync<T>(IQueryable<T> consulta, CancellationToken ct = default) => consulta.CountAsync(ct);

    public Task<bool> ExisteAsync<T>(IQueryable<T> consulta, CancellationToken ct = default) => consulta.AnyAsync(ct);

    public async Task<decimal> SomarAsync(IQueryable<decimal> consulta, CancellationToken ct = default) =>
        await consulta.SumAsync(ct).ConfigureAwait(false);

    public async Task SalvarAsync(CancellationToken ct = default)
    {
        // v117: gravou o horário da clínica ou a configuração do balcão: o que cada circuito guardou vence (LeiturasDaClinica).
        var mudouAClinica = banco.ChangeTracker.Entries().Any(e => e.State != EntityState.Unchanged
            && e.Entity is CDML.Dominio.Recepcao.PreferenciasDaRecepcao or CDML.Dominio.Recepcao.ConfiguracaoDoBalcao);
        try
        {
            await banco.SaveChangesAsync(ct).ConfigureAwait(false);
            if (mudouAClinica) LeiturasDaClinica.Mudou();

            // Cada caso de uso começa do banco: nada rastreado de um ato vaza para o próximo
            // (no Blazor o escopo dura a sessão inteira da tela).
            banco.ChangeTracker.Clear();
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new GravacaoConcorrenteException("Outra pessoa alterou este registro agora há pouco.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure })
        {
            throw new GravacaoConcorrenteException("Duas gravações se cruzaram no banco.", e);
        }
        // O Npgsql marca deadlock e falha de serialização como transitórios, e a estratégia de execução do EF (sem
        // repetição) os entrega EMBRULHADOS numa InvalidOperationException. Sem este caso, a nova tentativa de quem
        // chama nunca acontecia (deadlock visto no CI em Recorrencia_gera_sem_duplicar_e_alterar_so_afeta_o_futuro).
        catch (InvalidOperationException e) when (e.InnerException is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure } })
        {
            throw new GravacaoConcorrenteException("Duas gravações se cruzaram no banco.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            throw new RegistroRepetidoException("Registro repetido.", pg.ConstraintName, e);
        }
    }

    public void Descartar() => banco.ChangeTracker.Clear();
}
