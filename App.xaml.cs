namespace RFMacroIsland;

public partial class App : System.Windows.Application
{
    private Mutex? _mutex;
    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        _mutex = new Mutex(true, "RFMacroIsland.Single", out var first);
        if (!first) { Environment.Exit(0); }
        base.OnStartup(e);
    }
}
