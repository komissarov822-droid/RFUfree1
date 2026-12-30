using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Input;

namespace RFMacroIsland;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Raise(name);
    }
    protected void Raise(string name) => PropertyChanged?.Invoke(this, new(name));
}

public sealed class MacroAction : Observable
{
    private int _key, _delay = 1000;
    public int Key { get => _key; set { Set(ref _key, value); Raise(nameof(KeyName)); } }
    public int Delay { get => _delay; set { _delay = Math.Clamp(value, 50, 600000); Raise(nameof(Delay)); } }

    [JsonIgnore]
    public string KeyName
    {
        get
        {
            if (Key == 0) return "клавиша";
            var s = KeyInterop.KeyFromVirtualKey(Key).ToString();
            return s.Length == 2 && s[0] == 'D' && char.IsDigit(s[1]) ? s[1..] : s;
        }
    }
}

public sealed class Macro : Observable
{
    private string _name = "Макрос", _status = "";
    private int _target;
    private bool _running, _expanded;
    public string Name { get => _name; set => Set(ref _name, value); }
    public int Target { get => _target; set => Set(ref _target, value); }
    public ObservableCollection<MacroAction> Actions { get; set; } = new();
    [JsonIgnore] public string Status { get => _status; set => Set(ref _status, value); }
    [JsonIgnore] public bool IsExpanded { get => _expanded; set => Set(ref _expanded, value); }
    [JsonIgnore] public bool IsRunning { get => _running; set { Set(ref _running, value); Raise(nameof(IsIdle)); Raise(nameof(Glyph)); } }
    [JsonIgnore] public bool IsIdle => !IsRunning;
    [JsonIgnore] public string Glyph => IsRunning ? "■" : "▶";
}

public sealed class Slot : Observable
{
    private string _alias = "", _title = "", _process = "", _state = "Не найдено";
    private uint _pid;
    public int Number { get; init; }
    public string DefaultName => $"RF Online #{Number}";
    public string Alias { get => _alias; set { Set(ref _alias, value); Raise(nameof(DisplayName)); } }
    public string Title { get => _title; set => Set(ref _title, value); }
    public string Process { get => _process; set => Set(ref _process, value); }
    public uint Pid { get => _pid; set { Set(ref _pid, value); Raise(nameof(IsDetected)); } }
    public string State { get => _state; set => Set(ref _state, value); }
    public bool IsDetected => Pid != 0;
    public string DisplayName => string.IsNullOrWhiteSpace(Alias) ? DefaultName : Alias;
}

public sealed class WindowProfile
{
    public int Number { get; set; }
    public string Alias { get; set; } = "";
}
