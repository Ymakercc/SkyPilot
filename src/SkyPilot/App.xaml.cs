namespace SkyPilot;
public partial class App : System.Windows.Application
{
    internal bool TestMode { get; set; }
    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);
        if (!TestMode) new MainWindow().Show();
    }
}
