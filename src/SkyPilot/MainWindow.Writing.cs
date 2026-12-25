using System.Windows;
using System.Windows.Threading;

namespace SkyPilot;

public partial class MainWindow
{
    private WritingJob? job;
    private Target? selectedNote;
    private bool writing;
    internal bool Writing => writing;
    internal Func<Target?,WritingJob> CreateWriter {get;init;} = t=>new WritingJob(new NotepadEditor(t),DesktopInput.Last);
    private StopGesture gesture=new();
    private readonly DispatcherTimer noteTimer=new(DispatcherPriority.Input)
    {
        Interval=TimeSpan.FromMilliseconds(15)
    };
    private string? validation;
    private (WritingPhase Phase,string Status,int Count)? lastView;
    private bool workerRunning;

    private void PrepareNote(object sender,RoutedEventArgs e)
    {
        if(writing || session.Active || listening || confirm || workerRunning)return;
        ink=false;
        session.Reset();
        writing=true;
        selectedNote=NotepadEditor.Supported(Selected)?Selected:null;
        if(Selected!=demo && selectedNote==null)
        {
            writing=false;
            notice="所选记事本已失效，请刷新窗口列表。";
            Render();return;
        }
        NoteText.Text=WritingJob.Sample;
        validation=null;
        Practice.Visibility=Visibility.Collapsed;
        NotePanel.Visibility=Visibility.Visible;
        WriteNote.Visibility=Visibility.Collapsed;
        Targets.Visibility=RefreshBtn.Visibility=Visibility.Collapsed;
        ProbeBtn.IsEnabled=false;
        RenderWriting();
    }

    private void WatchWriting(object? sender,EventArgs e)
    {
        if(job==null || !job.Active)return;
        if(gesture.DoubleEscape(DesktopInput.Escape,Environment.TickCount64))job.Stop();
        else job.Poll();
        if(lastView!=(job.Phase,job.Status,job.Count))RenderWriting();
    }

    internal async void WriteClick(object sender,RoutedEventArgs e)
    {
        if(!writing)return;
        if(job!=null)
        {
            if(job.Phase==WritingPhase.Working)job.Pause();
            else if(job.Phase==WritingPhase.Paused)job.Resume();
            else if(!workerRunning)CloseWriting();
            Render();
            return;
        }
        // Only the full preview can grant access. The dock never initiates a real write.
        if(sender!=WriteAction || !IsVisible || workerRunning)return;
        var current=CreateWriter(selectedNote);
        Task work;
        try {work=current.Start(NoteText.Text);}
        catch(Exception ex) when(ex is Refused or ArgumentException)
        {
            validation=ex.Message;
            RenderWriting();
            return;
        }
        validation=null;
        workerRunning=true;
        job=current;
        gesture=new StopGesture();
        noteTimer.Tick+=WatchWriting;
        noteTimer.Start();
        RenderWriting();
        await work;
        workerRunning=false;
        noteTimer.Stop();
        noteTimer.Tick-=WatchWriting;
        if(closing)return;
        history.Insert(0,DateTime.Now.ToString("HH:mm:ss")+"　记事本　"+PhaseName(current.Phase));
        RenderWriting();
    }

    private void AbortWrite(object sender,RoutedEventArgs e)
    {
        if(job?.Active==true){job.Stop();RenderWriting();}
        else if(!workerRunning)CloseWriting();
    }

    private void EndWriting()
    {
        job?.Stop();
        noteTimer.Stop();
        noteTimer.Tick-=WatchWriting;
    }

    private void CloseWriting()
    {
        EndWriting();
        job=null;
        selectedNote=null;
        lastView=null;
        NoteText.Clear();
        Permission.ToolTip=null;
        writing=false;
        Practice.Visibility=WriteNote.Visibility=Targets.Visibility=RefreshBtn.Visibility=Visibility.Visible;
        NotePanel.Visibility=Visibility.Collapsed;
        notice="";
        session.Reset();
    }

    private static string PhaseName(WritingPhase state)=>state switch
    {
        WritingPhase.Ready=>"待授权",WritingPhase.Working=>"写入中",WritingPhase.Paused=>"已暂停",
        WritingPhase.Completed=>"已核对",WritingPhase.Error=>"已中止",_=>"已停止"
    };

    private void RenderWriting()
    {
        var phase=job?.Phase??WritingPhase.Ready;
        var text=job?.Status??"";
        int n=job?.Count??0;
        lastView=(phase,text,n);
        bool active=job?.Active==true;
        bool ready=job==null;
        bool paused=phase==WritingPhase.Paused;
        Permission.Text=selectedNote==null?"系统记事本　·　仅使用唯一窗口，必要时启动":$"记事本　·　进程 {selectedNote.Pid}　·　窗口 {selectedNote.Handle:X}";
        Permission.ToolTip=selectedNote?.Title;
        Permission.TextTrimming=TextTrimming.CharacterEllipsis;
        NoteText.IsReadOnly=!ready;
        NoteStatus.Text=validation??(ready?"本地逐行写入并核对，不保存、不上传。\n可编辑上方示例，最多 12 行、512 个字符。":text);
        NoteHelp.Text=ready?"授权后会切换至记事本，移动鼠标或按键会暂停。\n双击 Esc 或点击停止，结束本次任务。":
            active?"继续前会重新检查同一标签、插入点和已有正文。双击 Esc 或点停止结束本次任务。":"本次授权已失效。已写入的内容保留在记事本内。";
        Lines.Maximum=job?.Total??1;
        Lines.Value=n;
        WriteAction.Content=ready?"允许本次写入":paused?"核对并继续":active?"暂停":"返回面板";
        WriteAction.IsEnabled=active||!workerRunning;
        WriteStop.Content=ready?"取消":"停止";
        WriteStop.Visibility=ready||active?Visibility.Visible:Visibility.Hidden;
        Dock.Update(PhaseName(phase),active,paused,false,active||ready);
        Dock.Action.IsEnabled=active;
        Ink.Hide();
    }
}
