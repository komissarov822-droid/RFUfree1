using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RFMacroIsland;

public sealed record GameWindow(nint Handle, uint Pid, int Number, string ProcessName, string Title)
{
    public bool IsAlive => Native.IsWindow(Handle) && Native.GetWindowThreadProcessId(Handle, out var p) != 0 && p == Pid;
    public string? Problem()
    {
        if (!IsAlive) return "Окно закрыто";
        if (Native.IsHungAppWindow(Handle)) return "Игра не отвечает";
        return null;
    }
}

public sealed class GameWindowService
{
    private readonly Dictionary<nint, GameWindow> _known = new();
    public IReadOnlyCollection<GameWindow> Windows => _known.Values;
    public GameWindow? ByNumber(int n) => _known.Values.FirstOrDefault(w => w.Number == n);

    public void Refresh(string filter)
    {
        var names = filter.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var w in _known.Values.Where(w => !w.IsAlive).ToList()) _known.Remove(w.Handle);
        var matched = new HashSet<nint>();
        var found = new List<(nint Handle, uint Pid, DateTime Started, string Process, string Title)>();
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h)) return true;
            Native.GetWindowThreadProcessId(h, out var pid);
            if (pid == Environment.ProcessId) return true;
            try
            {
                using var p = Process.GetProcessById((int)pid);
                var process = p.ProcessName;
                if (!names.Any(n => process.Contains(n, StringComparison.OrdinalIgnoreCase))) return true;
                matched.Add(h);
                if (_known.ContainsKey(h)) return true;
                DateTime started = DateTime.MaxValue;
                try { started = p.StartTime; } catch (Win32Exception) { }
                found.Add((h, pid, started, process, Native.GetTitle(h)));
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return true;
        }, 0);
        foreach (var h in _known.Keys.Where(h => !matched.Contains(h)).ToList()) _known.Remove(h);
        foreach (var f in found.OrderBy(f => f.Started).ThenBy(f => f.Pid))
        {
            var number = 1;
            while (_known.Values.Any(w => w.Number == number)) number++;
            _known[f.Handle] = new GameWindow(f.Handle, f.Pid, number, f.Process, f.Title);
        }
    }
}
