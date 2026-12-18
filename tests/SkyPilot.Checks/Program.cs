using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Diagnostics;
using SkyPilot;

class Program
{
    static int count;
    static void Assert(bool ok,string name)
    {
        if(!ok) throw new Exception("FAIL " + name);
        Console.WriteLine($"PASS {++count} {name}");
    }
    [STAThread]
    static int Main(string[] args)
    {
        if(args.Contains("--fixture"))
        {
            var app=new Application();
            var window=new Window {Title="SkyPilot Test Fixture",Width=260,Height=120,Left=-8000,Top=-8000,ShowActivated=false};
            var timer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromSeconds(20) };
            timer.Tick+=(_,_)=>window.Close(); timer.Start();
            return app.Run(window);
        }
        var ui=new App();
        ui.InitializeComponent();
        ui.TestMode=true;
        ui.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        ui.Startup+=async (_,_)=>{
            try { await CheckSession(); await CheckProbe(); await CheckWindow(args); ui.Shutdown(0); }
            catch(Exception e){Console.Error.WriteLine(e);ui.Shutdown(1);}
        };
        return ui.Run();
    }
    static async Task CheckSession()
    {
        var target=new Target(1,1,"fixture");
        bool alive=true;
        var queue=new List<TaskCompletionSource<string>>();
        var s=new Session(token=>{var t=new TaskCompletionSource<string>();queue.Add(t);return t.Task;},t=>alive);
        var first=s.Start(target);
        await s.Start(target);
        Assert(s.State==Phase.Waiting && queue.Count==1,"duplicate start ignored");
        s.Pause(); Assert(s.State==Phase.Paused && s.Scope==target,"pause");
        var second=s.Resume();
        queue[0].SetResult("old"); await first;
        Assert(s.State==Phase.Waiting && s.Preview=="" && s.Discarded==1,"pause/resume rejects late reply");
        s.Stop();
        Assert(s.State==Phase.Stopped && s.Scope==null,"stop clears scope");
        var third=s.Start(target);
        queue[2].SetResult("new");await third;
        queue[1].SetResult("old");await second;
        Assert(s.State==Phase.Done && s.Preview=="new" && s.Scope==null,"late reply cannot replace newer result");
        var fourth=s.Start(target);
        alive=false; queue[3].SetResult("old"); await fourth;
        Assert(s.State==Phase.Lost && s.Preview=="","revalidate before delivery");
        await s.Start(target);
        Assert(queue.Count==4 && s.State==Phase.Lost,"reject missing target");
        alive=true;
        var fifth=s.Start(target);
        queue[4].SetException(new Exception()); await fifth;
        Assert(s.State==Phase.Error && s.Scope==null,"provider error releases scope");
        var sixth=s.Start(target);s.Pause();s.Stop();await s.Resume();queue[5].SetResult("x");await sixth;
        Assert(s.State==Phase.Stopped && s.Preview=="" && s.Discarded==1,"stop while paused");
    }
    static async Task CheckProbe()
    {
        var fake=new Fake();
        using var http=new HttpClient(fake);
        var result=await ApiProbe.Check(http,true,null,"test",default);
        Assert(fake.Calls==0 && result.Contains("缺少"),"no API request without key");
        result=await ApiProbe.Check(http,false,"dummy","test",default);
        Assert(fake.Calls==1 && fake.Auth==null && fake.Body==null && result.Contains("可达"),"anonymous network probe sends no body or credentials");
        result=await ApiProbe.Check(http,true,"dummy","test",default);
        Assert(result.Contains("401") && fake.Auth=="Bearer dummy" && fake.Body!.Contains("\"store\":false") && fake.Body.Contains("Reply OK."),"simulated 401 and fixed payload");
        fake.Status=429;
        Assert((await ApiProbe.Check(http,true,"dummy","test",default)).Contains("429"),"simulated 429");
        fake.Status=200;
        Assert((await ApiProbe.Check(http,true,"dummy","test",default)).Contains("已返回文本"),"simulated Responses success");
    }
    static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    static void Snapshot(Window view,string file)
    {
        view.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
        bmp.Render(view);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var stream=File.Create(file);
        encoder.Save(stream);
    }
    static async Task CheckWindow(string[] args)
    {
        var view=new MainWindow { WindowStartupLocation=WindowStartupLocation.Manual,Left=-9000,Top=-9000,ShowActivated=false,ShowInTaskbar=false };
        view.Show(); await Task.Delay(200);
        Assert(view.Targets.SelectedIndex==0 && view.MainBtn.IsEnabled,"WPF default selection");
        if(args.Length>0) Snapshot(view,Path.Combine(args[0],"demo.png"));
        Click(view.MainBtn);
        Assert(!view.Targets.IsEnabled && view.StopBtn.IsEnabled,"scope locked while running");
        Click(view.MainBtn);Assert(view.Model.State==Phase.Paused,"WPF pause");
        Click(view.MainBtn);Click(view.StopBtn);
        await Task.Delay(4350);
        Assert(view.Model.State==Phase.Stopped && view.Model.Discarded==2 && view.Model.Preview=="","both delayed demo replies discarded");
        Click(view.MainBtn); await Task.Delay(4300);
        Assert(view.Model.State==Phase.Done && view.Model.Preview.Length>0 && view.Targets.IsEnabled,"successful demo");
        var probe=new ProbeWindow {WindowStartupLocation=WindowStartupLocation.Manual,Left=-9000,Top=-9000,ShowActivated=false,ShowInTaskbar=false};
        probe.Show();await Task.Delay(120);
        if(args.Length>0) Snapshot(probe,Path.Combine(args[0],"probe.png"));
        probe.Close();
        var psi=new ProcessStartInfo(Environment.ProcessPath!) {UseShellExecute=false,CreateNoWindow=true};
        if(Path.GetFileNameWithoutExtension(psi.FileName)=="dotnet") psi.ArgumentList.Add(typeof(Program).Assembly.Location);
        psi.ArgumentList.Add("--fixture");
        using var child=Process.Start(psi)!;
        try {
            Target? t=null;
            for(int i=0;i<50 && t==null;i++){
                await Task.Delay(100);
                t=SkyPilot.Windows.List().FirstOrDefault(t=>t.Pid==child.Id);
            }
            Assert(t!=null && SkyPilot.Windows.Matches(t),"enumerate real external WPF fixture");
            Click(view.RefreshBtn);view.Targets.SelectedItem=t;
            Click(view.MainBtn);
            Assert(view.Model.Scope==t,"bind external window");
            child.CloseMainWindow(); await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4));
            await Task.Delay(500);
            Assert(view.Model.State==Phase.Lost && view.Model.Scope==null,"closing target invalidates task");
        } finally { if(!child.HasExited) child.Kill(); }
        view.Close();
    }
}

sealed class Fake : HttpMessageHandler
{
    internal int Calls,Status=401;
    internal string? Auth,Body;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
    {
        ++Calls;
        Auth=req.Headers.Authorization?.ToString();
        Body=req.Content==null?null:await req.Content.ReadAsStringAsync(token);
        return new HttpResponseMessage((HttpStatusCode)Status){
            Content=new StringContent("""{"status":"completed","output":[{"content":[{"text":"OK"}]}]}""")
        };
    }
}
