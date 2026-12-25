using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace SkyPilot;

internal sealed class Refused(string message) : Exception(message);
internal sealed class Takeover : Exception;
internal readonly record struct DocumentId(nint Window, int Pid, long Started, nint Editor, string Tab);
internal readonly record struct EditorState(DocumentId Id, string Text, int Start, int End, bool Focused);

internal static class DocumentGuard
{
    internal static string Normalize(string s) => s.Replace("\r\n","\n").Replace('\r','\n');
    internal static void Check(DocumentId bound, EditorState actual, string expected)
    {
        if (actual.Id!=bound) throw new Refused("文档或编辑器已切换，已终止写入。");
        if (!actual.Focused) throw new Takeover();
        if (Normalize(actual.Text)!=expected) throw new Refused("正文已变化，保留现场，不覆盖也不重试。");
        if (actual.Start!=actual.End || actual.Start!=expected.Length)
            throw new Refused("插入点不在文末，已取消后续写入。");
    }
}

internal interface IEditor
{
    void Open();
    void Activate();
    void CreateBlank(Action check);
    void Append(string expected,string addition,Action<Action> dispatch);
    void Verify(string expected);
}

// This adapter is intentionally narrow. It never types into the foreground window by default.
// Both the selected UIA tab and the native rich edit control must belong to this session.
internal sealed class NotepadEditor(Target? requested=null) : IEditor
{
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsChild(nint parent,nint child);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(nint hwnd,StringBuilder name,int length);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern nint SendMessageTimeout(nint hwnd,uint msg,nint w,string? text,uint flags,uint timeout,out nint result);
    private const uint GetSelection=0xB0,ReplaceSelection=0xC2;
    private nint window;
    private int pid;
    private long started;
    private DocumentId? bound;
    private bool creationSent;

    private static string Class(nint hwnd)
    {
        var name=new StringBuilder(96);
        GetClassName(hwnd,name,name.Capacity);
        return name.ToString();
    }
    private static long Identity(nint hwnd,out int processId)
    {
        GetWindowThreadProcessId(hwnd,out processId);
        using var process=Process.GetProcessById(processId);
        var path=process.MainModule?.FileName??"";
        var prefix=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps","Microsoft.WindowsNotepad_");
        if(Class(hwnd)!="Notepad" || !path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) ||
           !path.EndsWith(@"\Notepad\Notepad.exe",StringComparison.OrdinalIgnoreCase))
            throw new Refused("仅支持 Windows 11 系统记事本，请检查所选窗口。");
        return process.StartTime.ToUniversalTime().Ticks;
    }
    internal static bool Supported(Target? t)
    {
        if(t==null || Class(t.Handle)!="Notepad")return false;
        try { Identity(t.Handle,out int owner); return owner==t.Pid; }
        catch {return false;}
    }
    private static List<Target> Candidates()=>Windows.List().Where(Supported).ToList();
    public void Open()
    {
        var choices=requested!=null?new List<Target>{requested}:Candidates();
        if(choices.Count==0)
        {
            using var launch=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"notepad.exe")) {UseShellExecute=false});
            for(int i=0;i<70 && choices.Count==0;i++){Thread.Sleep(100);choices=Candidates();}
        }
        if(choices.Count!=1)throw new Refused("未找到唯一的系统记事本，请在目标列表选择一个窗口。");
        Target selected=choices[0];
        window=selected.Handle;
        started=Identity(window,out pid);
        if(pid!=selected.Pid || !Windows.Matches(selected))throw new Refused("所选窗口身份已变化，请重新选择。");
    }
    private void Validate(bool focus=true)
    {
        if(!IsWindowVisible(window) || !IsWindowEnabled(window) || IsIconic(window) ||
            Identity(window,out int id)!=started || id!=pid)
            throw new Refused("记事本已关闭、最小化或身份变化，任务结束。");
        if(focus && GetForegroundWindow()!=window)throw new Takeover();
    }
    public void Activate()
    {
        Validate(false);
        if(GetForegroundWindow()!=window)SetForegroundWindow(window);
        Thread.Sleep(180);
        Validate();
    }
    private AutomationElement Root()=>AutomationElement.FromHandle(window);
    private static AutomationElement[] ByType(AutomationElement root,ControlType type)=>
        root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,type)).Cast<AutomationElement>().ToArray();
    private static string Key(AutomationElement a)=>string.Join(".",a.GetRuntimeId());
    private static string CurrentTab(AutomationElement[] tabs)
    {
        var selected=tabs.Where(t=>t.TryGetCurrentPattern(SelectionItemPattern.Pattern,out object p)&&((SelectionItemPattern)p).Current.IsSelected).ToArray();
        if(selected.Length!=1) throw new Refused("无法唯一识别当前标签，已停止。");
        return Key(selected[0]);
    }
    private static AutomationElement Document(AutomationElement root)
    {
        var docs=ByType(root,ControlType.Document).Where(d=>d.Current.ClassName=="RichEditD2DPT" && !d.Current.IsOffscreen).ToArray();
        if(docs.Length!=1)throw new Refused("无法识别唯一的记事本编辑区。");
        return docs[0];
    }
    public void CreateBlank(Action check)
    {
        if(creationSent)throw new Refused("已尝试新建标签，未重复创建。请检查记事本。");
        Validate();
        var root=Root();
        var tabs=ByType(root,ControlType.TabItem);
        var before=tabs.Select(Key).ToHashSet();
        if(before.Count==0 || before.Count!=tabs.Length)throw new Refused("无法区分现有标签页，已停止。");
        nint oldEditor=Document(root).Current.NativeWindowHandle;
        var add=root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"AddButton"));
        if(add==null || !add.TryGetCurrentPattern(InvokePattern.Pattern,out object invoke))throw new Refused("记事本没有可用的新建标签按钮。");
        Validate();check();
        creationSent=true;
        ((InvokePattern)invoke).Invoke();
        // Never retry the click. If the result is ambiguous, leave the page untouched.
        for(int i=0;i<25;i++)
        {
            Thread.Sleep(100);
            Validate();
            var after=ByType(root,ControlType.TabItem);
            if(after.Length!=before.Count+1 || !before.IsSubsetOf(after.Select(Key)))continue;
            var selected=CurrentTab(after);
            if(before.Contains(selected))continue;
            var doc=Document(root);
            nint editor=doc.Current.NativeWindowHandle;
            if(editor==0 || oldEditor==editor || !doc.Current.HasKeyboardFocus)continue;
            bound=new(window,pid,started,editor,selected);
            Verify("");
            return;
        }
        throw new Refused("新建结果无法确认。未写入内容，请检查记事本标签。");
    }
    private EditorState Read()
    {
        Validate();
        if(bound is not DocumentId id)throw new Refused("未绑定新文档。");
        var root=Root();
        var tab=CurrentTab(ByType(root,ControlType.TabItem));
        if(tab!=id.Tab)throw new Refused("检测到标签切换，未读取其他标签正文。");
        var doc=Document(root);
        var props=doc.Current;
        nint editor=props.NativeWindowHandle;
        if(editor!=id.Editor || props.ProcessId!=pid || !IsChild(window,editor) || !IsWindowVisible(editor) ||
           !IsWindowEnabled(editor) || props.IsPassword || !props.IsEnabled || Class(editor)!="RichEditD2DPT")
            throw new Refused("编辑器身份或权限已变化，任务结束。");
        if(!props.HasKeyboardFocus) throw new Takeover();
        if(!doc.TryGetCurrentPattern(ValuePattern.Pattern,out object p) || ((ValuePattern)p).Current.IsReadOnly)
            throw new Refused("编辑器只读或无法核对内容。");
        string text=((ValuePattern)p).Current.Value;
        if(SendMessageTimeout(editor,GetSelection,0,null,0x22,500,out nint selection)==0 || selection==-1)
            throw new Refused("读取插入点失败，未继续写入。");
        return new(id,text,(int)selection&65535,((int)selection>>16)&65535,doc.Current.HasKeyboardFocus);
    }
    public void Verify(string expected)
    {
        var state=Read();
        DocumentGuard.Check(bound!.Value,state,expected);
        Validate();
    }
    public void Append(string expected,string addition,Action<Action> dispatch)
    {
        Verify(expected);
        nint editor=bound!.Value.Editor;
        if(!IsChild(window,editor)||!IsWindowVisible(editor)||GetForegroundWindow()!=window)throw new Takeover();
        dispatch(()=>
        {
            if(!IsChild(window,editor)||!IsWindowVisible(editor)||GetForegroundWindow()!=window)throw new Takeover();
            if(SendMessageTimeout(editor,ReplaceSelection,1,addition.Replace('\n','\r'),0x22,90,out _)==0)
                throw new Refused("写入回执超时，结果不确定，已停止且不会重发。");
        });
    }
}
