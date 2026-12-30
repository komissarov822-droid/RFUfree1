using System.IO;
using System.Text.Json;

namespace RFMacroIsland;

public sealed class AppSettings : Observable
{
    private double _opacity = 0.96;
    private bool _topmost = true;
    public double Opacity { get => _opacity; set => Set(ref _opacity, Math.Clamp(value, 0.35, 1)); }
    public bool Topmost { get => _topmost; set => Set(ref _topmost, value); }
    public string Accent { get; set; } = "#F2B84B";
    public string ProcessFilter { get; set; } = "rf_online;rfonline";
    public bool Compact { get; set; }
    public double Left { get; set; } = 100;
    public double Top { get; set; } = 100;
    public List<Macro> Macros { get; set; } = new();
    public List<WindowProfile> WindowProfiles { get; set; } = new();
}

public static class SettingsStore
{
    private static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RFMacroIsland");
    private static readonly string FilePath = Path.Combine(Dir, "settings.json");
    private static string _last = "";

    public static AppSettings Load()
    {
        AppSettings s = new();
        try
        {
            if (File.Exists(FilePath)) s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? s;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            try { File.Copy(FilePath, FilePath + ".bad", true); } catch (IOException) { }
        }
        s.Macros ??= new();
        s.WindowProfiles ??= new();
        while (s.Macros.Count < 5) s.Macros.Add(new Macro { Name = $"Макрос {s.Macros.Count + 1}" });
        if (s.Macros.Count > 5) s.Macros.RemoveRange(5, s.Macros.Count - 5);
        foreach (var m in s.Macros)
        {
            m.Actions ??= new();
            while (m.Actions.Count > 5) m.Actions.RemoveAt(5);
        }
        return s;
    }

    public static void Save(AppSettings s)
    {
        var json = JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true });
        if (json == _last) return;
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath + ".tmp", json);
            File.Move(FilePath + ".tmp", FilePath, true);
            _last = json;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
