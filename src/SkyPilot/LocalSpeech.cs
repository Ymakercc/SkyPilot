using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace SkyPilot;

internal sealed class LocalSpeech(string directory)
{
    private Process? worker;

    internal void Finish()
    {
        try { worker?.StandardInput.WriteLine("stop"); }
        catch(Exception e) when(e is IOException or InvalidOperationException) { }
    }

    internal async Task<string> Run(string? wav,Action<string> progress,CancellationToken ct)
    {
        if(worker!=null) throw new InvalidOperationException();
        string python=Path.Combine(directory,"python","python.exe");
        string script=Path.Combine(directory,"worker.py");
        if(!File.Exists(python)||!File.Exists(script)||!File.Exists(Path.Combine(directory,"model","model.bin")))
            throw new AssistantError("缺少本地语音包，请将语音包解压到 SkyPilot.exe 所在目录。");
        var info=new ProcessStartInfo(python) {
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=directory,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Encoding.UTF8,StandardInputEncoding=new UTF8Encoding(false)
        };
        info.Environment.Clear();
        foreach(var name in new[]{"SystemRoot","WINDIR","TEMP","TMP","SystemDrive","NUMBER_OF_PROCESSORS","PROCESSOR_ARCHITECTURE"})
            info.Environment[name]=Environment.GetEnvironmentVariable(name);
        info.Environment["PATH"]=Environment.SystemDirectory;
        foreach(var arg in new[]{"-I","-B","-X","utf8",script,wav==null?"--mic":"--wav"})
            info.ArgumentList.Add(arg);
        if(wav!=null)info.ArgumentList.Add(Path.GetFullPath(wav));
        ct.ThrowIfCancellationRequested();
        using var proc=Process.Start(info)??throw new AssistantError("语音进程启动失败。");
        worker=proc;
        static void Stop(Process process)
        {
            try { if(!process.HasExited) process.Kill(true); }
            catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        using var registration=ct.Register(()=>Stop(proc));
        try
        {
            proc.BeginErrorReadLine();
            string? result=null;
            while(await proc.StandardOutput.ReadLineAsync(ct) is string line)
            {
                ct.ThrowIfCancellationRequested();
                using var json=JsonDocument.Parse(line);
                switch(json.RootElement.GetProperty("state").GetString())
                {
                    case "listening": progress("录音中");break;
                    case "processing": progress("识别中");break;
                    case "done": result=json.RootElement.GetProperty("text").GetString();break;
                    case "device": throw new AssistantError("麦克风不可用或录音中断，请检查默认输入设备和权限。");
                    case "format": throw new AssistantError("请选择 20 秒以内的 PCM16 WAV，单声道或双声道。");
                    case "silence": throw new AssistantError("没听清，请靠近麦克风再试。");
                    default: throw new AssistantError("本地识别失败，请检查语音包。");
                }
            }
            await proc.WaitForExitAsync(ct);
            if(proc.ExitCode!=0||string.IsNullOrWhiteSpace(result))throw new AssistantError("语音进程异常退出，请检查语音包。");
            return result;
        }
        finally { Stop(proc);worker=null; }
    }
}
