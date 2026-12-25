using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace SkyPilot;

public partial class MainWindow : Window
{
    private readonly Session session = new(Demo.Reply, Windows.Matches);
    private readonly DispatcherTimer timer = new() { Interval=TimeSpan.FromMilliseconds(100) };
    private readonly Stopwatch thinking = new();
    private readonly List<string> history = [];
    private readonly bool testing = ((App)Application.Current).TestMode;
    internal Session Model => session;
    internal DockWindow Dock {get;}
    internal SampleWindow? Sample {get; private set;}
    internal InkWindow Ink {get;} = new();
    private Target? demo;
    private Phase previous;
    private bool closing, ink=true, confirm, ready, listening;
    private int mode, example;
    private long lastEscape=-2000;
    private string notice="";
    private readonly Stopwatch voiceTime = new();

    public MainWindow()
    {
        InitializeComponent();
        Dock = new DockWindow(this);
        session.Changed += Render;
        Loaded += OnReady;
        Closed += Shutdown;
        timer.Tick += (_,_) => {
            session.Validate();
            if(session.State==Phase.Waiting) Progress.Value=Math.Min(98,thinking.Elapsed.TotalMilliseconds/40);
            if(listening && voiceTime.ElapsedMilliseconds>1700)
            {
                listening=false;
                Prompt.Text=example==1?"写一首四行春诗":example==2?"搜索 OpenAI":"设置按钮在哪里？";
                notice="模拟转写完成，请检查示例指令后提交。";
                Render();
            }
            Follow();
        };
    }

    private void OnReady(object sender,RoutedEventArgs e)
    {
        if(ready)return;
        ready=true;
        var area=SystemParameters.WorkArea;
        if(!testing)
        {
            Left=area.Right-ActualWidth-Math.Max(12,area.Width*.045);
            Top=area.Top+Math.Max(0,(area.Height-ActualHeight-62)/2);
            Dock.Left=area.Left+(area.Width-Dock.Width)/2;
            Dock.Top=area.Bottom-Dock.Height-12;
        }
        else {Dock.Left=-8200;Dock.Top=-8200;}
        CreateSample();
        Dock.Closing+=(_,args)=>{if(!closing){args.Cancel=true;Dispatcher.InvokeAsync(Close);}};
        Dock.Show();
        Reload(true);
        timer.Start();
    }

    private void CreateSample()
    {
        var area=SystemParameters.WorkArea;
        var sample=new SampleWindow {ShowInTaskbar=!testing};
        Sample=sample;
        sample.Width=Math.Clamp(area.Width*.53,360,735);
        sample.Height=Math.Clamp(area.Height*.54,330,495);
        sample.Left=testing?-8200:Math.Max(area.Left+5,Left-sample.Width-42);
        sample.Top=testing?-8400:area.Top+Math.Max(0,(area.Height-sample.Height-62)/2);
        sample.PreviewKeyDown+=HandleKey;
        sample.LocationChanged+=(_,_)=>{if(!closing && sample.IsLoaded)Follow();};
        sample.Closed+=(_,_)=>{
            Sample=null;
            if(closing)return;
            ink=false;
            Ink.Hide();
            bool selected=Selected==demo;
            session.Validate();
            if(selected && session.State!=Phase.Lost)
            {
                confirm=listening=false;
                notice="示例窗口已关闭。点击刷新可重新打开。";
                Render();
            }
        };
        sample.Show();
        sample.UpdateLayout();
        demo=new Target(new WindowInteropHelper(sample).Handle,(uint)Environment.ProcessId,sample.Title);
    }

    private void Shutdown(object? sender,EventArgs e)
    {
        closing=true;timer.Stop();session.Stop();EndWriting();
        Ink.Close(); Dock.Close(); Sample?.Close();
    }

    private void Reload(bool first=false)
    {
        var old=Targets.SelectedItem as Target;
        var list=Windows.List();
        list.Insert(0,demo! with {Title="内置练习窗口 · SkyPilot"});
        Targets.ItemsSource=list;
        Targets.SelectedItem=list.FirstOrDefault(t=>t==old)??list[0];
        ink=Selected==demo && (first || mode==0);
        Render();
    }

    private Target? Selected => Targets.SelectedItem is Target t ? (t.Handle==demo?.Handle?demo:t) : null;
    private bool CanMark => Selected==demo && Sample!=null && mode==0 && !session.Active && !listening;
    private void Follow()=>Ink.Follow(Sample,ink&&CanMark,testing);
    internal async void MainClick(object sender,RoutedEventArgs e)
    {
        if(listening)return;
        if(session.State==Phase.Waiting) {session.Pause();return;}
        thinking.Restart();
        if(session.State==Phase.Paused){await session.Resume();return;}
        if(Selected is not Target target || !Windows.Matches(target))
        {
            session.Reset(); notice="窗口已失效，请刷新列表。"; Render();return;
        }
        if(target==demo)
        {
            string input=Prompt.Text.Trim();
            if(input.Contains("设置")||input.Contains("齿轮")) example=0;
            else if(input.Contains('诗')) example=1;
            else if(input.Contains("搜索")||input.Contains("OpenAI",StringComparison.OrdinalIgnoreCase))example=2;
            else {notice="请选择找设置、写春诗或搜索 OpenAI。";Render();return;}
            if(example==0) mode=0;
            if(example!=0 && !confirm)
            {
                session.Reset();confirm=true;ink=false;mode=1;
                notice=example==1?"仅更新练习窗口，模拟新建空白文档、写入四行诗并核对。不会保存文件。":"仅在练习窗口模拟输入 OpenAI 和显示搜索结果，不访问网站。";
                Render();return;
            }
            if(confirm)mode=2;
        }
        else {mode=0;example=0;}
        ink=false;confirm=false;notice="";
        await session.Start(target);
    }

    private void Render()
    {
        if(!ready||closing)return;
        if(writing){RenderWriting();return;}
        Phase state=session.State;
        if(state!=previous)
        {
            previous=state;
            if(state==Phase.Done)
            {
                if(Selected==demo && Sample!=null)
                {
                    if(example==0)ink=true;
                    else Sample.Display(example==2);
                }
                history.Insert(0,DateTime.Now.ToString("HH:mm:ss")+"　"+(Selected==demo?new[]{"设置指引","模拟写诗","模拟搜索"}[example]:"窗口绑定检查")+"　完成");
            }
            if(state==Phase.Lost || state==Phase.Stopped)
            {
                ink=false;
                history.Insert(0,DateTime.Now.ToString("HH:mm:ss")+(state==Phase.Lost?"　目标失效":"　已停止"));
            }
        }
        bool busy=session.Active;
        bool internalPage=Selected==demo;
        bool locked=busy||confirm||listening;
        bool valid=Selected!=null&&(!internalPage||Sample!=null);
        WriteNote.IsEnabled=!locked && (internalPage || NotepadEditor.Supported(Selected));
        WriteNote.ToolTip=WriteNote.IsEnabled?"仅在系统记事本新建空白标签，需单独授权":"请先结束当前任务并选择练习窗口或系统记事本。";
        Targets.IsEnabled=RefreshBtn.IsEnabled=ProbeBtn.IsEnabled=!locked;
        Guide.IsEnabled=Plan.IsEnabled=Run.IsEnabled=Poem.IsEnabled=Search.IsEnabled=Voice.IsEnabled=Prompt.IsEnabled=!locked&&internalPage&&valid;
        ToggleInk.IsEnabled=CanMark || (state==Phase.Paused && internalPage && valid);
        ToggleInk.Content=state==Phase.Paused && internalPage?"改为指引":ink?"隐藏标注":"显示标注";
        StopBtn.IsEnabled=busy||ink||confirm||listening;
        StopBtn.Content=confirm?"拒绝":"停止";
        MainBtn.IsEnabled=valid&&!listening;
        MainBtn.Content=confirm?"仅本次允许":state switch
        {
            Phase.Waiting=>"暂停", Phase.Paused=>"继续", _=>internalPage?"开始演示":"验证绑定"
        };
        var modes=new[]{Guide,Plan,Run};
        for(int i=0;i<modes.Length;i++)
        {
            modes[i].Foreground=(Brush)FindResource(i==mode?"Mint":"Muted");
            modes[i].Background=i==mode?new SolidColorBrush(Color.FromRgb(41,63,76)):Brushes.Transparent;
        }
        string status=state switch
        {
            Phase.Waiting=>"演示中",Phase.Paused=>"已暂停",Phase.Done=>"已完成",Phase.Lost=>"目标失效",
            Phase.Stopped=>"已停止",Phase.Error=>"演示失败",_=>"等待指令"
        };
        string title=example switch{1=>"写一首四行春诗",2=>"搜索 OpenAI",_=>"定位设置按钮"};
        string hint="只显示指引，不发送键鼠输入。";
        if(!internalPage){title="外部窗口绑定检查";hint="仅核对窗口身份和关闭事件，不读取内容或执行操作。";}
        if(state==Phase.Waiting)hint="正在等待模拟响应。暂停或停止后，迟到的回复将被丢弃。";
        if(state==Phase.Paused)hint="旧请求已作废。继续时会先校验目标并重新发起演示。";
        if(state==Phase.Done)hint=internalPage?(example==0?"点击练习窗口右上角的齿轮，标注不会挡住鼠标。":"示例结果已显示在练习窗口。没有访问网页或写入文件。"):"当前窗口绑定有效，未执行键鼠操作。";
        if(state==Phase.Stopped){title="任务已停止";hint="已取消待执行动作，之前完成的内容保留。";}
        if(state==Phase.Error)hint="本次演示结束，请重新选择窗口。";
        if(state==Phase.Lost){title="窗口已关闭或发生变化";hint="任务已结束。刷新列表后重新选择，不会转向其他窗口。";}
        if(ink&&CanMark){status="指引中";title="设置在窗口右上角";hint="点击练习窗口右上角的齿轮，试试切换正文字号。";}
        if(example>0&&state==Phase.Idle&&!confirm&&!listening)hint=mode==1?"预演会先展示操作步骤和范围，不会直接更改内容。":"仅演示本地操作，开始前需本次授权。";
        if(confirm){status="等待确认";title="允许本次模拟操作？";}
        if(listening){status="模拟聆听";title="正在模拟语音转写…";hint="没有调用麦克风，完成后可修改文字。";}
        if(notice.Length>0&&!busy&&!listening)hint=notice;
        if(!valid&&internalPage) {status="目标失效";title="练习窗口已关闭";hint="刷新列表可重新打开练习窗口。";}
        StateLabel.Text="●  "+status; Headline.Text=title; Hint.Text=hint;
        Permission.Text=internalPage?"仅限练习窗口　 ·　 不截屏、不录音、不上传":"仅校验窗口身份　 ·　 不捕获画面";
        Progress.Visibility=busy?Visibility.Visible:Visibility.Collapsed;
        if(state!=Phase.Paused)Progress.Value=0;
        Note.Text=session.Discarded>0?$"丢弃 {session.Discarded} 条旧回复":"麦克风关闭";
        Dock.Update(status,busy,state==Phase.Paused,CanMark,StopBtn.IsEnabled);
        Dock.Action.IsEnabled=busy||Voice.IsEnabled;
        Follow();
    }
    internal void StopClick(object sender,RoutedEventArgs e)
    {
        if(writing){AbortWrite(sender,e);return;}
        if(!StopBtn.IsEnabled)return;
        ink=listening=confirm=false;
        notice="";
        if(session.Active)session.Stop();
        else {session.Reset();notice="本次演示已结束，未执行其他操作。";}
        Render();
    }
    internal void InkClick(object sender,RoutedEventArgs e)
    {
        if(session.State==Phase.Paused && Selected==demo && Sample!=null)
        {
            session.Stop();
            ChooseExample(0,0);
            ink=true;
            Render();
            return;
        }
        if(!CanMark)return;
        ink=!ink;notice="";Render();
    }
    private void ChooseExample(int id,int tab)
    {
        if(session.Active||confirm||listening)return;
        example=id;mode=tab;ink=false;notice="";
        Prompt.Text=new[]{"设置按钮在哪里？","写一首四行春诗","搜索 OpenAI"}[id];
        session.Reset();
    }
    private void SelectMode(object sender,RoutedEventArgs e)
    {
        int tab=int.Parse((string)((Button)sender).Tag);
        ChooseExample(tab==0?0:Math.Max(1,example),tab);
        if(tab==0)ink=true;
        else notice=tab==1?"先查看模拟操作范围，确认后才会演示。":"执行仅限内置练习窗口，开始前仍需本次授权。";
        Render();
    }
    private void ChoosePoem(object sender,RoutedEventArgs e)=>ChooseExample(1,1);
    private void ChooseSearch(object sender,RoutedEventArgs e)=>ChooseExample(2,1);
    internal void SimulateSpeech(object sender,RoutedEventArgs e)
    {
        if(!Voice.IsEnabled)return;
        if(!IsVisible)TogglePanel();
        session.Reset();ink=false;listening=true;voiceTime.Restart();Render();
    }
    internal void TogglePanel()
    {
        if(IsVisible)Hide();else Show();
        Render();
    }
    private void Selection(object sender,RoutedEventArgs e)
    {
        if(!ready||session.Active)return;
        mode=example=0;ink=false;notice="";
        Prompt.Text=Selected==demo?"设置按钮在哪里？":"验证所选窗口是否仍然有效";
        session.Reset();
    }
    private void RefreshList(object sender,RoutedEventArgs e){ if(Sample==null)CreateSample();Reload(); }
    private void OpenProbe(object sender,RoutedEventArgs e)=>new ProbeWindow{Owner=this}.ShowDialog();
    private void ShowHistory(object sender,RoutedEventArgs e)
    {
        if(writing){job?.Pause();RenderWriting();}
        session.Pause();
        MessageBox.Show(this,history.Count==0?"还没有完成的任务。":string.Join("\n",history.Take(10)),"本次历史 · 最近 10 条");
    }
    private void DragBar(object sender,MouseButtonEventArgs e){if(e.LeftButton==MouseButtonState.Pressed)DragMove();}
    private void CollapsePanel(object sender,RoutedEventArgs e)=>TogglePanel();
    private void ExitApp(object sender,RoutedEventArgs e)=>Close();
    private void SubmitKey(object sender,KeyEventArgs e){if(e.Key==Key.Enter && MainBtn.IsEnabled){e.Handled=true;MainClick(sender,e);}}
    internal void HandleKey(object sender,KeyEventArgs e)
    {
        if(writing)return;
        if(e.Key!=Key.Escape||e.IsRepeat)return;
        long now=Environment.TickCount64;
        if(now-lastEscape<850){StopClick(sender,e);lastEscape=-2000;}
        else {lastEscape=now;if(session.State==Phase.Waiting)session.Pause();}
        e.Handled=true;
    }
}
