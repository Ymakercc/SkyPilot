using System.Runtime.InteropServices;

namespace SkyPilot;

internal static class DesktopInput
{
    [StructLayout(LayoutKind.Sequential)] private struct Stamp { public uint Size, Time; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref Stamp input);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    internal static bool Escape => GetAsyncKeyState(27)<0;
    internal static uint Last()
    {
        var stamp=new Stamp {Size=8};
        if(!GetLastInputInfo(ref stamp)) throw new Refused("无法检查人工输入，停止操作。");
        return stamp.Time;
    }
}

internal sealed class StopGesture
{
    private bool down;
    private long first=-2000;
    internal bool DoubleEscape(bool pressed,long now)
    {
        bool rising=pressed&&!down;
        down=pressed;
        if(!rising)return false;
        bool stop=now-first<=850;
        first=stop?-2000:now;
        return stop;
    }
}

internal enum WritingPhase { Ready, Working, Paused, Stopped, Completed, Error }

// Only one worker may own the binding. A pause invalidates any pending dispatch.
// Never repeat a sent append, including when the following read-back fails.
internal sealed class WritingJob(IEditor editor,Func<uint> lastInput,int interval=900)
{
    internal const string Sample="风把柳枝吹成信笺，\n一行新绿落在窗前。\n燕子衔来昨夜的雨，\n轻轻点醒三月的田。";
    private readonly object gate=new();
    private readonly CancellationTokenSource cancel=new();
    private int epoch;
    private uint baseline;
    private volatile WritingPhase phase;
    internal WritingPhase Phase=>phase;
    internal volatile string Status="等待本次授权";
    internal volatile int Count;
    internal int Total {get;private set;}
    internal bool Active=>phase is WritingPhase.Working or WritingPhase.Paused;
    internal void Pause()
    {
        lock(gate)
        {
            if(phase!=WritingPhase.Working)return;
            epoch++;
            Status="检测到接管或焦点变化。继续前将重新核对文档。";
            phase=WritingPhase.Paused;
        }
    }
    internal void Resume()
    {
        lock(gate)
        {
            if(phase!=WritingPhase.Paused)return;
            try {baseline=lastInput();}
            catch(Refused e){End(WritingPhase.Error,e.Message);return;}
            Status="正在重新检查目标…";
            phase=WritingPhase.Working;
        }
    }
    internal void Stop()=>End(WritingPhase.Stopped,"已停止。已写入内容保留，未保存文件。");
    private void End(WritingPhase final,string message)
    {
        lock(gate)
        {
            if(!Active)return;
            epoch++;
            Status=message;
            phase=final;
        }
        cancel.Cancel();
    }
    internal void Poll()
    {
        lock(gate)
        {
            if(phase!=WritingPhase.Working)return;
            try {if(lastInput()!=baseline)Pause();}
            catch(Refused e){End(WritingPhase.Error,e.Message);}
        }
    }
    private void Check(int version)
    {
        lock(gate)
        {
            Poll();
            if(!Active)throw new OperationCanceledException();
            if(phase==WritingPhase.Paused || epoch!=version)throw new Takeover();
        }
    }
    internal Task Start(string text)
    {
        string[] lines=DocumentGuard.Normalize(text).Split('\n');
        if(text.Length>512 || lines.Length>12 || lines.Any(x=>string.IsNullOrWhiteSpace(x)||x.Any(char.IsControl)))
            throw new ArgumentException("请输入 1 至 12 行非空纯文本，总长不超过 512 字符。");
        lock(gate)
        {
            if(phase!=WritingPhase.Ready)throw new InvalidOperationException();
            baseline=lastInput();
            Total=lines.Length;
            Status="正在确认系统记事本…";
            phase=WritingPhase.Working;
        }
        return Task.Run(()=>Execute(lines));
    }
    private async Task Execute(string[] lines)
    {
        bool opened=false,created=false;
        string expected="";
        var token=cancel.Token;
        int focusedEpoch=-1;
        try
        {
            while(Active)
            {
                if(phase==WritingPhase.Paused){await Task.Delay(40,token);continue;}
                int version=Volatile.Read(ref epoch);
                try
                {
                    Check(version);
                    if(!opened){editor.Open();opened=true;}
                    Check(version);
                    if(focusedEpoch!=version){editor.Activate();focusedEpoch=version;}
                    Check(version);
                    if(!created)
                    {
                        editor.CreateBlank(()=>Check(version));
                        created=true;
                    }
                    Check(version);
                    editor.Verify(expected);
                    Check(version);
                    if(Count==lines.Length)
                    {
                        End(WritingPhase.Completed,$"已读回并核对 {Count} 行。文档未保存。");
                        return;
                    }
                    lock(gate)
                    {
                        Check(version);
                        Status=$"已核对 {Count} / {Total} 行，移动鼠标或按键可暂停。";
                    }
                    await Task.Delay(interval,token);
                    Check(version);
                    string chunk=(Count==0?"":"\n")+lines[Count];
                    editor.Append(expected,chunk,send=>{
                        lock(gate)
                        {
                            Check(version);
                            send();
                        }
                    });
                    expected+=chunk;
                    Count++;
                    await Task.Delay(65,token);
                }
                catch(Takeover){if(version==Volatile.Read(ref epoch)) Pause();}
            }
        }
        catch(OperationCanceledException) when(!Active){ }
        catch(Refused ex){End(WritingPhase.Error,ex.Message);}
        catch(Exception){End(WritingPhase.Error,"目标窗口不可用或验证失败。未重试，请检查已写入内容。");}
    }
}
