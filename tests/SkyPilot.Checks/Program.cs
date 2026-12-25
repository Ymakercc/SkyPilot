using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using SkyPilot;

partial class Program
{
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern nint SendMessageW(nint window, int message, nint wp, nint lp);
    [DllImport("user32.dll")] static extern nint WindowFromPoint(System.Drawing.Point point);
    static int count;
    static void Assert(bool ok,string name)
    {
        if(!ok) throw new Exception("FAIL " + name);
        Console.WriteLine($"PASS {++count} {name}");
    }
    [STAThread]
    static int Main(string[] args)
    {
        if(args.Contains("--notepad-live"))
        {
            try
            {
                var t=SkyPilot.Windows.List().Where(NotepadEditor.Supported).Single();
                var job=new WritingJob(new NotepadEditor(t),DesktopInput.Last,450);
                var work=job.Start(WritingJob.Sample);
                for(int i=0;i<240&&!work.IsCompleted;i++){
                    job.Poll();
                    if(job.Phase==WritingPhase.Paused){Console.WriteLine(job.Status);job.Stop();}
                    Thread.Sleep(50);
                }
                if(!work.IsCompleted)job.Stop();
                Console.WriteLine($"{job.Phase} {job.Count} {job.Status}");
                return job.Phase==WritingPhase.Completed?0:1;
            }
            catch(Exception ex){Console.WriteLine(ex.GetType().Name+" "+(ex is Refused ? ex.Message:"")+ex.StackTrace);return 1;}
        }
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
            try { await CheckSession(); await CheckProbe(); await CheckAssistant(args); await CheckWriting(); await CheckWindow(args); ui.Shutdown(0); }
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
        var standIn=new FakeEditor();
        var view=new MainWindow { WindowStartupLocation=WindowStartupLocation.Manual,Left=-9000,Top=-9000,ShowActivated=false,ShowInTaskbar=false,CreateWriter=_=>new WritingJob(standIn,()=>0,180) };
        view.Show(); await Task.Delay(200);
        Assert(view.Targets.SelectedIndex==0 && view.MainBtn.IsEnabled,"WPF default selection");
        if(args.Length>0) Snapshot(view,Path.Combine(args[0],"demo.png"));
        var sample=view.Sample!;
        Assert(view.Dock.IsVisible && sample.IsVisible && view.Ink.IsVisible,"three independent surfaces plus practice page");
        if(args.Length>0)
        {
            Snapshot(view.Dock,Path.Combine(args[0],"dock.png"));
            Snapshot(view.Ink,Path.Combine(args[0],"ink.png"));
            Snapshot(sample,Path.Combine(args[0],"sample.png"));
        }
        nint ink=view.Ink.Handle;
        Assert((InkWindow.GetStyle(ink,-20)&InkWindow.PassThrough)==InkWindow.PassThrough,"layered, transparent, tool window and no-activate styles");
        Assert(SendMessageW(ink,0x84,0,0)==-1 && SendMessageW(ink,0x21,0,0)==3,"native hit test yields transparent and mouse activation refused");
        var before=GetForegroundWindow();
        Click(view.ToggleInk); Assert(!view.Ink.IsVisible,"hide ink");
        Click(view.Dock.Ink); await Task.Delay(120);
        Assert(view.Ink.IsVisible && GetForegroundWindow()==before,"show ink without changing foreground window");
        var center=sample.Gear.PointToScreen(new Point(17,17));
        var pos=view.Ink.PointToScreen(new Point(165.5,27.5));
        Assert((center-pos).Length<3,"ink aligned to gear");
        sample.Left+=57;sample.Top+=22;await Task.Delay(220);
        center=sample.Gear.PointToScreen(new Point(17,17));
        pos=view.Ink.PointToScreen(new Point(165.5,27.5));
        Assert((center-pos).Length<3,"ink follows sample movement");
        var hit=WindowFromPoint(new System.Drawing.Point((int)center.X,(int)center.Y));
        Assert(hit==new WindowInteropHelper(sample).Handle,"Win32 hit resolves to the underlying practice page");
        Click(sample.Gear);
        Assert(sample.Body.FontSize==19,"practice control responds beneath annotation");
        Click(view.Dock.Expand);
        Assert(!view.IsVisible && view.Dock.IsVisible,"collapse leaves control bar available");
        Click(view.Dock.Expand);await Task.Delay(150);
        Assert(view.IsVisible && view.Ink.IsVisible,"restore panel");
        Click(view.MainBtn);
        Assert(!view.Targets.IsEnabled && view.StopBtn.IsEnabled,"scope locked while running");
        Click(view.Dock.Action);Assert(view.Model.State==Phase.Paused,"pause from dock");
        Click(view.MainBtn);Click(view.Dock.Expand);Click(view.Dock.Stop);Click(view.Dock.Expand);
        await Task.Delay(4350);
        Assert(view.Model.State==Phase.Stopped && view.Model.Discarded==2 && view.Model.Preview=="","both delayed demo replies discarded");
        Click(view.MainBtn); await Task.Delay(4300);
        Assert(view.Model.State==Phase.Done && view.Model.Preview.Length>0 && view.Targets.IsEnabled,"successful demo");
        Click(view.Poem);Click(view.MainBtn);
        Assert(view.MainBtn.Content.ToString()=="仅本次允许" && !view.Model.Active,"preview before changes");
        Click(view.StopBtn);
        Assert(sample.Body.Text==SampleWindow.Intro && !view.Model.Active,"deny preserves practice content");
        Click(view.Poem);Click(view.MainBtn);Click(view.MainBtn);Click(view.Dock.Action);
        Click(view.ToggleInk);
        Assert(view.Ink.IsVisible && !view.Model.Active && sample.Body.Text==SampleWindow.Intro,"switch to guidance while paused");
        await Task.Delay(4150);
        Assert(sample.Body.Text==SampleWindow.Intro && view.Ink.IsVisible,"redirect cannot revive old action");
        Click(view.Poem);Click(view.MainBtn);Click(view.MainBtn);
        await Task.Delay(4250);
        Assert(view.Model.State==Phase.Done && sample.Body.Text.Split('\n').Length==4,"approved simulated document update");
        Click(view.Search);Click(view.MainBtn);Click(view.MainBtn);
        sample.Close();await Task.Delay(200);
        Assert(view.Model.State==Phase.Lost && !view.Ink.IsVisible,"lost practice page cancels work and hides ink");
        Click(view.RefreshBtn);await Task.Delay(100);
        Assert(view.Sample!=sample && view.Sample!.Body.Text==SampleWindow.Intro,"fresh binding after re-open");
        Click(view.WriteNote);await Task.Delay(150);
        Assert(view.Writing && !view.Ink.IsVisible && !view.Dock.Action.IsEnabled && !view.ProbeBtn.IsEnabled,"real action requires dedicated approval");
        if(args.Length>0)Snapshot(view,Path.Combine(args[0],"writing.png"));
        view.NoteText.Text="   ";
        Click(view.WriteAction);
        Assert(view.NoteStatus.Text.Contains("非空") && !view.NoteText.IsReadOnly,"invalid body rejected");
        Click(view.Dock.Stop);
        Assert(!view.Writing && view.NoteText.Text=="" && view.Practice.IsVisible,"cancel preview clears body");
        Click(view.WriteNote);view.NoteText.Text="第一行\r\n第二行";
        Click(view.WriteAction);Click(view.Dock.Action);
        Assert(view.NoteText.IsReadOnly && view.WriteAction.Content.ToString()=="核对并继续","dock pause freezes approved payload");
        Click(view.Dock.Action);
        for(int i=0;i<100&&view.WriteAction.Content.ToString()!="返回面板";i++)await Task.Delay(40);
        Assert(standIn.Text=="第一行\n第二行"&&view.NoteStatus.Text.Contains("已读回"),"UI approval and resume complete on test adapter");
        Click(view.WriteAction);
        Assert(!view.Writing && view.NoteText.Text=="","completed task returns to demo without saving body");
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
            Assert(!view.WriteNote.IsEnabled,"cannot write to arbitrary external application");
            Click(view.MainBtn);
            Assert(view.Model.Scope==t,"bind external window");
            child.CloseMainWindow(); await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4));
            await Task.Delay(500);
            Assert(view.Model.State==Phase.Lost && view.Model.Scope==null,"closing target invalidates task");
        } finally { if(!child.HasExited) child.Kill(); }
        view.Close();
        Assert(!view.Dock.IsVisible && !view.Ink.IsVisible && view.Sample==null,"all windows shut down");
    }
}

sealed class Fake : HttpMessageHandler
{
    internal string Response="""{"status":"completed","output":[{"content":[{"text":"OK"}]}]}""";
    internal string? Endpoint;
    internal int Calls,Status=401;
    internal string? Auth,Body;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
    {
        ++Calls;
        Endpoint=req.RequestUri?.ToString();
        Auth=req.Headers.Authorization?.ToString();
        Body=req.Content==null?null:await req.Content.ReadAsStringAsync(token);
        return new HttpResponseMessage((HttpStatusCode)Status){
            Content=new StringContent(Response)
        };
    }
}
