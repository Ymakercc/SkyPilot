using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Diagnostics;

namespace SkyPilot;
public partial class MainWindow : Window
{
    private readonly Session session = new(Demo.Reply, Windows.Matches);
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly Stopwatch thinking = new();
    private Target demo = null!;
    private bool closing;
    internal Session Model => session;

    public MainWindow()
    {
        InitializeComponent();
        session.Changed += Render;
        SourceInitialized += (_,_) =>
        {
            demo = new(new WindowInteropHelper(this).Handle,(uint)Environment.ProcessId,Title);
            Reload();
        };
        timer.Tick += (_,_) =>
        {
            session.Validate();
            if (session.State == Phase.Waiting) Progress.Value = Math.Min(98, thinking.Elapsed.TotalMilliseconds/40);
        };
        Loaded += (_,_) => timer.Start();
        Closed += (_,_) => { closing=true; timer.Stop(); session.Stop(); };
    }

    private void Reload()
    {
        var previous = Targets.SelectedItem as Target;
        var list = Windows.List();
        list.Insert(0, demo with { Title="内置测试窗口 · SkyPilot" });
        Targets.ItemsSource = list;
        Targets.SelectedItem = list.FirstOrDefault(t=>t==previous) ?? list[0];
        Render();
    }

    private Target? Selected => Targets.SelectedItem is Target t ? (t.Handle==demo.Handle ? demo : t) : null;

    private async void MainClick(object sender, RoutedEventArgs e)
    {
        if (session.State == Phase.Waiting) { session.Pause(); return; }
        thinking.Restart();
        if (session.State == Phase.Paused) await session.Resume();
        else if (Selected is Target target) await session.Start(target);
    }

    private void Render()
    {
        if (closing) return;
        var state = session.State;
        Targets.IsEnabled = RefreshBtn.IsEnabled = ProbeBtn.IsEnabled = !session.Active;
        StopBtn.IsEnabled = session.Active;
        MainBtn.IsEnabled = Selected != null;
        MainBtn.Content = state switch {
            Phase.Waiting => "暂停", Phase.Paused => "继续演示",
            Phase.Idle => "开始演示", _ => "重新演示" };
        (StateLabel.Text,Hint.Text) = state switch
        {
            Phase.Waiting => ("等待回复","模拟模型正在等待 4 秒。现在可以暂停或停止，观察旧回复如何被丢弃。"),
            Phase.Paused => ("已暂停","旧请求已失效。继续时会重新检查目标，并发起一次新的模拟请求。"),
            Phase.Done => ("已完成","模拟建议  ·  " + session.Preview),
            Phase.Stopped => ("已停止","本次授权已结束。即使旧回复随后到达，也不会显示为执行结果。"),
            Phase.Lost => ("窗口已变更","目标已关闭、隐藏或标题有变化。请刷新列表并重新选择。"),
            Phase.Error => ("模拟失败","任务已结束。请重新选择窗口后再试。"),
            _ => ("待开始","演示会在 4 秒后返回固定建议。你可以随时暂停或终止任务。")
        };
        Permission.Text = session.Active ? "仅校验所选窗口身份  ·  不读取内容或操作窗口" : "未授权操作  ·  不截屏、不录音、不上传窗口信息";
        Progress.Value = state == Phase.Done ? 100 : (state == Phase.Paused ? Progress.Value : 0);
        Note.Text = session.Discarded > 0 ? $"已丢弃 {session.Discarded} 条过期回复" : "指引模式  /  麦克风关闭";
    }
    private void Selection(object sender, RoutedEventArgs e) { if (demo!=null) session.Reset(); }
    private void StopClick(object sender,RoutedEventArgs e) => session.Stop();
    private void RefreshList(object sender,RoutedEventArgs e) => Reload();
    private void OpenProbe(object sender,RoutedEventArgs e) => new ProbeWindow { Owner=this }.ShowDialog();
    private void DragBar(object sender,MouseButtonEventArgs e) { if(e.LeftButton==MouseButtonState.Pressed) DragMove(); }
    private void MinimizeApp(object sender,RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void CloseApp(object sender,RoutedEventArgs e) => Close();
}
