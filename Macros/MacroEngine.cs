using System.Collections.Concurrent;

namespace RFMacroIsland;

public sealed class MacroEngine
{
    private sealed class Run { public CancellationTokenSource Cts = new(); public Task Task = Task.CompletedTask; }
    private readonly ConcurrentDictionary<Macro, Run> _runs = new();
    private readonly ConcurrentDictionary<nint, SemaphoreSlim> _gates = new();
    private readonly ConcurrentBag<Task> _tasks = new();

    /// <summary>Макрос остановился сам (вызывается из фонового потока).</summary>
    public event Action<Macro, string>? Faulted;

    public void Start(Macro macro, GameWindow target)
    {
        var steps = macro.Actions.Where(a => a.Key != 0).Select(a => (a.Key, a.Delay)).ToArray();
        var run = new Run();
        if (steps.Length == 0 || !_runs.TryAdd(macro, run)) return;
        var token = run.Cts.Token;
        run.Task = Task.Run(async () =>
        {
            var reason = "";
            try
            {
                while (true)
                    foreach (var (key, delay) in steps)
                    {
                        await Press(target, key, token);
                        await Task.Delay(delay, token);
                    }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { reason = e.Message; }
            if (_runs.TryRemove(new KeyValuePair<Macro, Run>(macro, run))) Faulted?.Invoke(macro, reason);
        });
        _tasks.Add(run.Task);
    }

    // Нажатия в одно окно идут по очереди, чтобы макросы не перебивали друг друга.
    public async Task Press(GameWindow target, int vk, CancellationToken token = default)
    {
        var gate = _gates.GetOrAdd(target.Handle, _ => new SemaphoreSlim(1));
        await gate.WaitAsync(token);
        try
        {
            if (target.Problem() is { } problem) throw new InvalidOperationException(problem);
            var scan = Native.MapVirtualKey((uint)vk, 0);
            var extended = vk is >= 0x21 and <= 0x28 or 0x2D or 0x2E or 0x6F or 0x90;
            uint l = 1u | (scan << 16) | (extended ? 1u << 24 : 0u);
            var sys = vk == 0x79; // F10
            if (!Native.PostMessage(target.Handle, sys ? 0x104u : 0x100u, vk, unchecked((int)l)))
                throw new InvalidOperationException("Windows отклонила нажатие");
            try { await Task.Delay(40, token); }
            finally { Native.PostMessage(target.Handle, sys ? 0x105u : 0x101u, vk, unchecked((int)(l | 0xC0000000u))); }
        }
        finally { gate.Release(); }
    }

    public void Stop(Macro macro) { if (_runs.TryRemove(macro, out var r)) r.Cts.Cancel(); }
    public void StopAll() { foreach (var m in _runs.Keys) Stop(m); }

    /// <summary>Остановка при выходе: дожидаемся отпускания клавиш.</summary>
    public void Shutdown() { StopAll(); Task.WaitAll(_tasks.ToArray(), 1000); }
}
