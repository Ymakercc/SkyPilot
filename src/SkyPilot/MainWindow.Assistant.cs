using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using Microsoft.Win32;

namespace SkyPilot;

public partial class MainWindow
{
    private readonly CloudSettings cloud=new();
    internal Func<CloudSettings,string,CancellationToken,Task<Suggestion>> Ask { get; init; }=Cloud.Ask;
    internal LocalSpeech Speech { get; init; }=new(Path.Combine(AppContext.BaseDirectory,"speech"));
    private bool assistant;
    private CancellationTokenSource? pendingAi;
    private string activity="";
    private Suggestion? suggestion;

    private void OpenAssistant(object sender,RoutedEventArgs e)
    {
        if(assistant||writing||session.Active||confirm)return;
        if(!IsVisible)TogglePanel();
        ink=false;
        assistant=true;
        Tools.Visibility=Practice.Visibility=Visibility.Collapsed;
        AssistantPanel.Visibility=Visibility.Visible;
        AiStatus.Text="请打字或录音。确认后再发送文字，可能产生 API 费用。";
        session.Reset();
        Request.Focus();
    }

    private void LeaveAssistant()
    {
        assistant=false;
        Request.Text="";
        ClearAnswer();
        AssistantPanel.Visibility=Visibility.Collapsed;
        Tools.Visibility=Practice.Visibility=Visibility.Visible;
        Render();
    }

    private void BackOrStop(object sender,RoutedEventArgs e)
    {
        if(pendingAi==null){LeaveAssistant();return;}
        pendingAi.Cancel();
        AiStatus.Text="已停止，不再接收本次结果。";
        RenderAssistant();
    }

    private void ClearAnswer()
    {
        suggestion=null;
        Answer.Clear();
    }

    private void RequestChanged(object sender,System.Windows.Controls.TextChangedEventArgs e)
    {
        if(!assistant)return;
        ClearAnswer();
        if(pendingAi==null)AiStatus.Text="可直接预览原文，也可发送上方文字至 OpenAI，可能产生 API 费用。";
        RenderAssistant();
    }

    private void RenderAssistant()
    {
        bool busy=pendingAi!=null;
        bool recording=activity=="录音中"&&pendingAi?.IsCancellationRequested==false;
        bool text=!string.IsNullOrWhiteSpace(Request.Text)&&Request.Text.Length<=512;
        bool note=Selected==demo||NotepadEditor.Supported(Selected);
        bool guide=suggestion?.Action=="guide";
        Permission.Text="语音仅在本机处理　·　"+(testing?"模拟云端回复":cloud.ResolveKey().Length==0?"云端未配置，点齿轮设置":cloud.Model);
        Permission.TextTrimming=TextTrimming.CharacterEllipsis;
        Targets.IsEnabled=RefreshBtn.IsEnabled=ProbeBtn.IsEnabled=Import.IsEnabled=!busy;
        Request.IsReadOnly=busy;
        Record.IsEnabled=!busy||recording;
        Record.Content=recording?"结束录音并识别":"开始录音 · 最长 20 秒";
        LocalDraft.IsEnabled=!busy&&note&&text;
        LocalDraft.ToolTip=note?"不经过云端，将上面的文字送入预览":"请先选择系统记事本或练习窗口";
        Send.IsEnabled=!busy&&text;
        UseAnswer.Content=guide?"标出练习窗口的设置":"预览记事本草稿";
        UseAnswer.IsEnabled=!busy&&(guide?Selected==demo&&Sample!=null:note&&suggestion?.Action=="draft");
        AiBack.Content=busy?"停止":"返回";
        AiBack.IsEnabled=pendingAi?.IsCancellationRequested!=true;
        Dock.Update(busy?activity:"助手就绪",false,false,false,busy);
        Dock.Action.IsEnabled=Record.IsEnabled;
        if(recording)
        {
            Dock.Action.Content="\uE71A";
            Dock.Action.ToolTip="结束录音并识别";
            AutomationProperties.SetName(Dock.Action,"结束录音并识别");
        }
        Ink.Hide();
    }

    internal async void VoiceClick(object sender,RoutedEventArgs e)
    {
        if(writing||session.Active||confirm)return;
        if(!assistant)OpenAssistant(sender,e);
        if(activity=="录音中"){Speech.Finish();return;}
        if(pendingAi==null)await Listen(null);
    }

    private async void ImportWav(object sender,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog {Filter="PCM16 WAV 音频|*.wav",CheckFileExists=true};
        if(dialog.ShowDialog(this)==true)await Listen(dialog.FileName);
    }

    internal Task Listen(string? wav)=>RunAssistant(wav==null?"启动录音":"识别中",async ct=>{
        var text=await Speech.Run(wav,state=>{
            if(ct.IsCancellationRequested||closing)return;
            activity=state;
            AiStatus.Text=state=="录音中"?"正在录音，停顿约 1.3 秒后自动识别。也可手动结束。":"正在本地识别中文，音频不会上传。";
            RenderAssistant();
        },ct);
        ct.ThrowIfCancellationRequested();
        Request.Text=text;
        AiStatus.Text=text.Length>512?"转写超过 512 字符，请先缩短文字。":"转写完成，请检查文字。尚未发送到云端。";
        history.Insert(0,$"{DateTime.Now:HH:mm:ss}　中文转写　完成");
    });

    private async void SendCloud(object sender,RoutedEventArgs e)
    {
        var text=Request.Text;
        await RunAssistant("云端生成",async ct=>{
            var result=await Ask(cloud,text,ct);
            ct.ThrowIfCancellationRequested();
            if(text!=Request.Text)return;
            suggestion=result;
            Answer.Text=result.Text;
            AiStatus.Text=result.Action switch {
                "draft"=>"已生成草稿。请核对后进入写入预览，尚未操作记事本。",
                "guide"=>"可选择内置练习窗口查看标注。",
                _=>"云端已回复，未执行桌面操作。"
            };
            history.Insert(0,$"{DateTime.Now:HH:mm:ss}　云端助手　已回复");
        });
    }

    private async Task RunAssistant(string state,Func<CancellationToken,Task> run)
    {
        if(!assistant||pendingAi!=null||closing)return;
        using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(60));
        pendingAi=cts;
        activity=state;
        ClearAnswer();
        AiStatus.Text=state=="云端生成"?"等待 OpenAI 回复。停止后会丢弃回复，已发送的文字无法撤回。":state+"…";
        RenderAssistant();
        try { await run(cts.Token); }
        catch(AssistantError ex) { AiStatus.Text=ex.Message; }
        catch(HttpRequestException) { AiStatus.Text="网络连接失败，请检查代理或网络设置。"; }
        catch(OperationCanceledException){ AiStatus.Text="任务已取消或超时。"; }
        catch(Exception){ AiStatus.Text="任务失败，请检查设置或本地语音包。"; }
        finally
        {
            pendingAi=null;
            activity="";
            if(cts.IsCancellationRequested)AiStatus.Text="已停止或超时，本次结果已丢弃。";
            if(!closing)RenderAssistant();
        }
    }

    private void Transfer(object sender,RoutedEventArgs e)
    {
        if(!assistant||pendingAi!=null)return;
        if(sender==UseAnswer&&suggestion?.Action=="guide"&&Selected==demo&&Sample!=null)
        {
            LeaveAssistant(); ChooseExample(0,0);ink=true;Render();return;
        }
        var text=sender==LocalDraft?Request.Text:suggestion?.Action=="draft"?suggestion.Text:null;
        if(string.IsNullOrWhiteSpace(text)||text.Length>512||!(Selected==demo||NotepadEditor.Supported(Selected)))return;
        LeaveAssistant();
        PrepareNote(WriteNote,e);
        if(writing)NoteText.Text=text;
    }
}
