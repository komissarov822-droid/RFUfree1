using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace RFMacroIsland;

public partial class MainWindow : Window
{
    public AppSettings S { get; } = SettingsStore.Load();
    public ObservableCollection<Slot> Slots { get; } = new(Enumerable.Range(1, 10).Select(i => new Slot { Number = i }));
    private readonly GameWindowService _games = new();
    private readonly MacroEngine _engine = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private nint _hwnd;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = new { S, Slots };
        Left = Math.Clamp(S.Left, SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100);
        Top = Math.Clamp(S.Top, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100);
        ApplyAccent();
        Topmost = S.Topmost;
        S.PropertyChanged += (_, _) => Topmost = S.Compact || S.Topmost;
        _engine.Faulted += (m, reason) => Dispatcher.BeginInvoke(() => { m.IsRunning = false; m.Status = string.IsNullOrWhiteSpace(reason) ? "Остановлен" : reason; });
        _timer.Tick += (_, _) => { RefreshWindows(); SaveWindowProfiles(); SettingsStore.Save(S); };
        RefreshWindows();
        _timer.Start();
        Loaded += (_, _) => Fade(Root);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd)!.AddHook(Hook);
        if (!Native.RegisterHotKey(_hwnd, 1, 0x2 | 0x4, 0x7B))
            HotkeyText.Text = "Глобальная остановка: Ctrl + Shift + F12 (комбинация занята)";
        ApplyCompact();
    }

    private nint Hook(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x312 && w == 1) { StopEverything(); handled = true; }
        return 0;
    }

    private void RefreshWindows()
    {
        _games.Refresh(S.ProcessFilter);
        foreach (var slot in Slots)
        {
            var game = _games.ByNumber(slot.Number);
            slot.Pid = game?.Pid ?? 0;
            slot.Title = game?.Title ?? "";
            slot.Process = game?.ProcessName ?? "";
            slot.State = game == null ? "Не найдено" : game.Problem() ?? "Найдено";
            var profile = S.WindowProfiles.FirstOrDefault(p => p.Number == slot.Number);
            if (profile != null && slot.Alias != profile.Alias) slot.Alias = profile.Alias;
        }
        var detected = _games.Windows.OrderBy(w => w.Number).ToList();
        WindowsText.Text = detected.Count == 0
            ? "Игровые окна не обнаружены. Проверьте фильтр процессов в настройках."
            : string.Join("   ·   ", detected.Select(w => $"{Slots[w.Number - 1].DisplayName}: {w.Title}"));
        foreach (var macro in S.Macros)
            if (macro.Target > 0 && _games.ByNumber(macro.Target) == null && !macro.IsRunning)
                macro.Status = "Назначенное окно сейчас не найдено";
    }

    private void SaveWindowProfiles()
    {
        foreach (var slot in Slots)
        {
            var profile = S.WindowProfiles.FirstOrDefault(p => p.Number == slot.Number);
            if (profile == null) { profile = new WindowProfile { Number = slot.Number }; S.WindowProfiles.Add(profile); }
            profile.Alias = slot.Alias;
        }
    }

    private static Macro MacroOf(object sender) => (Macro)((FrameworkElement)sender).DataContext;

    private GameWindow? Target(Macro m)
    {
        var w = _games.ByNumber(m.Target);
        m.Status = w == null ? "Выберите обнаруженное окно RF Online" : w.Problem() ?? "";
        return m.Status == "" ? w : null;
    }

    private void ToggleMacro(object sender, RoutedEventArgs e)
    {
        var m = MacroOf(sender);
        if (m.IsRunning) { _engine.Stop(m); m.IsRunning = false; m.Status = "Остановлен"; return; }
        if (!m.Actions.Any(a => a.Key != 0)) { m.Status = "Добавьте хотя бы одно действие"; m.IsExpanded = true; return; }
        if (Target(m) is not { } w) return;
        m.Status = "Работает";
        m.IsRunning = true;
        _engine.Start(m, w);
    }

    private void StopEverything()
    {
        _engine.StopAll();
        foreach (var m in S.Macros) { m.IsRunning = false; if (m.Status == "Работает") m.Status = "Остановлен"; }
    }
    private void StopAll(object sender, RoutedEventArgs e) => StopEverything();
    private void Expand(object sender, RoutedEventArgs e) { var m = MacroOf(sender); m.IsExpanded = !m.IsExpanded; }

    private void AddAction(object sender, RoutedEventArgs e)
    {
        var m = MacroOf(sender);
        if (m.Actions.Count < 5) m.Actions.Add(new MacroAction()); else m.Status = "Максимум 5 действий";
    }
    private void RemoveAction(object sender, RoutedEventArgs e)
    {
        var a = (MacroAction)((FrameworkElement)sender).DataContext;
        foreach (var m in S.Macros) m.Actions.Remove(a);
    }
    private void CaptureKey(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return;
        var vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk != 0) ((MacroAction)((FrameworkElement)sender).DataContext).Key = vk;
    }
    private async void TestKey(object sender, RoutedEventArgs e)
    {
        var a = (MacroAction)((FrameworkElement)sender).DataContext;
        var m = S.Macros.First(x => x.Actions.Contains(a));
        if (a.Key == 0 || Target(m) is not { } w) return;
        try { await _engine.Press(w, a.Key); m.Status = "Команда отправлена. Проверьте реакцию в игре."; }
        catch (InvalidOperationException ex) { m.Status = ex.Message; }
    }

    private void RefreshClick(object sender, RoutedEventArgs e) { RefreshWindows(); SaveWindowProfiles(); SettingsStore.Save(S); }
    private void TogglePage(object sender, RoutedEventArgs e)
    {
        var settings = SettingsPage.Visibility != Visibility.Visible;
        SettingsPage.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        MainPage.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        Fade(settings ? SettingsPage : MainPage);
    }
    private void ToggleCompact(object sender, RoutedEventArgs e) { S.Compact = !S.Compact; ApplyCompact(); }
    private void ApplyCompact()
    {
        Visibility V(bool b) => b ? Visibility.Visible : Visibility.Collapsed;
        CompactPage.Visibility = V(S.Compact);
        MainPage.Visibility = V(!S.Compact);
        SettingsPage.Visibility = Visibility.Collapsed;
        Width = S.Compact ? 230 : 520;
        Topmost = S.Compact || S.Topmost;
        var style = Native.GetWindowLong(_hwnd, -20);
        Native.SetWindowLong(_hwnd, -20, S.Compact ? style | 0x08000000 : style & ~0x08000000);
        Fade(S.Compact ? CompactPage : MainPage);
    }
    private static void Fade(UIElement el) => el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
    private void ApplyAccent()
    {
        try { Application.Current.Resources["Accent"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(S.Accent)); }
        catch (FormatException) { S.Accent = "#5AA9FF"; }
    }
    private void Drag(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void CloseApp(object sender, RoutedEventArgs e) => Close();
    protected override void OnClosing(CancelEventArgs e)
    {
        _timer.Stop();
        _engine.Shutdown();
        SaveWindowProfiles();
        if (WindowState == WindowState.Normal) { S.Left = Left; S.Top = Top; }
        SettingsStore.Save(S);
        Native.UnregisterHotKey(_hwnd, 1);
        base.OnClosing(e);
    }
}
