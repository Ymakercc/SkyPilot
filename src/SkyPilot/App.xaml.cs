namespace SkyPilot;
public partial class App : System.Windows.Application
{
    internal bool TestMode { get; set; }
    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);
        if (TestMode) return;
        if (!e.Args.Contains("--self-check"))
        {
            new MainWindow().Show();
            return;
        }
        // Start the published UI off screen without activating any window.
        TestMode=true;
        ShutdownMode=System.Windows.ShutdownMode.OnExplicitShutdown;
        var panel=new MainWindow { Left=-9000,Top=-9000,ShowActivated=false,ShowInTaskbar=false };
        panel.Show();
        Dispatcher.InvokeAsync(() =>
        {
            bool ok=panel.Dock.IsVisible && panel.Ink.IsVisible && panel.Sample is {IsVisible:true};
            panel.Close();
            Shutdown(ok?0:1);
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }
}
