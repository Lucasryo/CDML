using System.Data.Common;
using System.Runtime.CompilerServices;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CDML.Infraestrutura.Persistencia;

/// <summary>
/// v98-2, item 4: o banco é o lugar central que vê TODA gravação de agendamento (recepção, médico, portal, tarefas). Antes de salvar,
/// anota o dia e o profissional de cada agendamento novo, mudado ou removido (no remarcar, também o dia e o profissional de antes),
/// do pedido do portal e do recebimento no balcão (e do estorno dele);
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

    public async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await AnotarAsync(eventData.Context, cancellationToken).ConfigureAwait(false);
        return result;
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

    /// <summary>O que salvou, anotado; o profissional do recebimento que não está na memória é lido do banco (aqui, síncrono).</summary>
    private void Anotar(DbContext? contexto)
    {
        if (Coletar(contexto) is not { } coleta) return;
        var doBanco = coleta.Faltam.Count == 0 ? [] : ProfissionaisDosAgendamentos(contexto!, coleta.Faltam).ToDictionary(a => a.Id, a => a.ProfissionalId);
        Guardar(contexto!, coleta, doBanco);
    }

    /// <summary>O mesmo no caminho assíncrono: a leitura do banco é assíncrona (nota da Qualidade sobre o e5b09c89: não segura uma thread).</summary>
    private async ValueTask AnotarAsync(DbContext? contexto, CancellationToken ct)
    {
        if (Coletar(contexto) is not { } coleta) return;
        var doBanco = coleta.Faltam.Count == 0 ? [] : await ProfissionaisDosAgendamentos(contexto!, coleta.Faltam).ToDictionaryAsync(a => a.Id, a => a.ProfissionalId, ct).ConfigureAwait(false);
        Guardar(contexto!, coleta, doBanco);
    }

    private sealed record Coleta(List<MudancaNaAgenda> Mudancas, List<RecebimentoNoBalcao> Recebimentos, Dictionary<Guid, Guid> NaMemoria, List<Guid> Faltam);

    private sealed record ProfissionalDoAgendamento(Guid Id, Guid ProfissionalId);

    private static IQueryable<ProfissionalDoAgendamento> ProfissionaisDosAgendamentos(DbContext contexto, List<Guid> ids) =>
        contexto.Set<Agendamento>().AsNoTracking().Where(a => ids.Contains(a.Id)).Select(a => new ProfissionalDoAgendamento(a.Id, a.ProfissionalId));

    private void Guardar(DbContext contexto, Coleta coleta, Dictionary<Guid, Guid> doBanco)
    {
        var mudancas = coleta.Mudancas;
        mudancas.AddRange(coleta.Recebimentos.Select(r => new MudancaNaAgenda(r.Data,
            coleta.NaMemoria.TryGetValue(r.AgendamentoId, out var p) ? p : doBanco.TryGetValue(r.AgendamentoId, out var b) ? b : null)));
        if (mudancas.Count == 0) return;
        _pendentes.GetOrCreateValue(contexto).UnionWith(mudancas);
    }

    private static Coleta? Coletar(DbContext? contexto)
    {
        if (contexto is null) return null;
        var mudancas = new List<MudancaNaAgenda>();
        var mudou = contexto.ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
        foreach (var e in mudou)
        {
            switch (e.Entity)
            {
                case Agendamento a:
                    mudancas.Add(new MudancaNaAgenda(a.Data, a.ProfissionalId));
                    if (e.State != EntityState.Added)
                        mudancas.Add(new MudancaNaAgenda(e.OriginalValues.GetValue<DateOnly>(nameof(Agendamento.Data)), e.OriginalValues.GetValue<Guid>(nameof(Agendamento.ProfissionalId))));
                    break;
                case PedidoDeAgendamento p:
                    // O pedido do portal reserva o horário (e a recepção pode propor outro): a agenda daquele dia mudou.
                    mudancas.Add(new MudancaNaAgenda(p.Data, p.ProfissionalId));
                    if (p.DataProposta is { } proposta) mudancas.Add(new MudancaNaAgenda(proposta, p.ProfissionalPropostoId ?? p.ProfissionalId));
                    break;
            }
        }

        // Revisão da Qualidade do 4f51ddab: o recebimento no balcão (e o estorno dele) muda o "Pago" e o "a receber" da recepção. O
        // dia é o do atendimento; o profissional, o do agendamento (na memória, ou lido do banco); sem ele, só o dia.
        var recebimentos = mudou.Select(e => e.Entity).OfType<RecebimentoNoBalcao>().ToList();
        var naMemoria = recebimentos.Count == 0 ? [] : contexto.ChangeTracker.Entries<Agendamento>().ToDictionary(e => e.Entity.Id, e => e.Entity.ProfissionalId);
        var faltam = recebimentos.Select(r => r.AgendamentoId).Where(id => !naMemoria.ContainsKey(id)).Distinct().ToList();
        return new Coleta(mudancas, recebimentos, naMemoria, faltam);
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
