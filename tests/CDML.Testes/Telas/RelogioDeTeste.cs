namespace CDML.Testes.Telas;

/// <summary>
/// Relógio dos prazos (TimeProvider) em que o tempo só anda quando o teste manda (<see cref="Avancar"/>). As telas de
/// teste usam este relógio nas notificações: o aviso de sucesso some sozinho em 5 s de relógio de verdade, e um teste
/// que levasse mais do que isso numa máquina carregada veria o aviso já ter saído.
/// </summary>
public sealed class RelogioDeTeste : TimeProvider
{
    private readonly List<TimerDeTeste> _timers = [];
    private DateTimeOffset _agora = new(2026, 11, 12, 13, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _agora;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var t = new TimerDeTeste(this, callback, state);
        t.Change(dueTime, period);
        _timers.Add(t);
        return t;
    }

    public void Avancar(TimeSpan quanto)
    {
        _agora += quanto;
        foreach (var t in _timers.ToList()) t.Conferir(_agora);
    }

    private sealed class TimerDeTeste(RelogioDeTeste relogio, TimerCallback callback, object? state) : ITimer
    {
        private DateTimeOffset? _vence;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            _vence = dueTime == Timeout.InfiniteTimeSpan ? null : relogio._agora + dueTime;
            return true;
        }

        public void Conferir(DateTimeOffset agora)
        {
            if (_vence is not { } v || v > agora) return;
            _vence = null;
            callback(state);
        }

        public void Dispose() => _vence = null;

        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }
}
