using System.Data.Common;
using System.Runtime.CompilerServices;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CDML.Infraestrutura.Persistencia;

/// <summary>
/// v98-2, item 4: o banco é o lugar central que vê TODA gravação de agendamento (recepção, médico, portal, tarefas). Antes de salvar,
/// anota o dia e o profissional de cada agendamento novo, mudado ou removido (no remarcar, também o dia e o profissional de antes);
/// depois que o banco confirmou, publica em <see cref="AvisosDaAgenda"/>. Dentro de uma transação, espera o commit (antes dele, a
/// tela que relesse ainda veria o dado velho); no rollback ou na falha, descarta.
/// </summary>
public sealed class AvisoDaAgendaAoSalvar(AvisosDaAgenda avisos) : ISaveChangesInterceptor, IDbTransactionInterceptor
{
    private readonly ConditionalWeakTable<DbContext, HashSet<MudancaNaAgenda>> _pendentes = new();

    public InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Anotar(eventData.Context);
        return result;
    }

    public ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Anotar(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        PublicarSeConfirmado(eventData.Context);
        return result;
    }

    public ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        PublicarSeConfirmado(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (eventData.Context is { } c && c.Database.CurrentTransaction is null) _pendentes.Remove(c);
    }

    public Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        SaveChangesFailed(eventData);
        return Task.CompletedTask;
    }

    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => Publicar(eventData.Context);

    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Publicar(eventData.Context);
        return Task.CompletedTask;
    }

    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData)
    {
        if (eventData.Context is { } c) _pendentes.Remove(c);
    }

    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        TransactionRolledBack(transaction, eventData);
        return Task.CompletedTask;
    }

    private void Anotar(DbContext? contexto)
    {
        if (contexto is null) return;
        var mudancas = contexto.ChangeTracker.Entries<Agendamento>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .SelectMany(e => e.State == EntityState.Added
                ? [new MudancaNaAgenda(e.Entity.Data, e.Entity.ProfissionalId)]
                : new[]
                {
                    new MudancaNaAgenda(e.Entity.Data, e.Entity.ProfissionalId),
                    new MudancaNaAgenda(e.OriginalValues.GetValue<DateOnly>(nameof(Agendamento.Data)), e.OriginalValues.GetValue<Guid>(nameof(Agendamento.ProfissionalId))),
                })
            .ToList();
        if (mudancas.Count == 0) return;
        _pendentes.GetOrCreateValue(contexto).UnionWith(mudancas);
    }

    private void PublicarSeConfirmado(DbContext? contexto)
    {
        if (contexto is not null && contexto.Database.CurrentTransaction is null) Publicar(contexto);
    }

    private void Publicar(DbContext? contexto)
    {
        if (contexto is null || !_pendentes.TryGetValue(contexto, out var mudancas)) return;
        _pendentes.Remove(contexto);
        avisos.Publicar(mudancas.ToList());
    }
}
