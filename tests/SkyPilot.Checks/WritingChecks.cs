using SkyPilot;

partial class Program
{
    private static async Task CheckWriting()
    {
        var id=new DocumentId(100,99,824,321,"tab");
        var valid=new EditorState(id,"春\r\n天",3,3,true);
        DocumentGuard.Check(id,valid,"春\n天");
        Assert(true,"CRLF normalizes and caret aligns");
        var mutations=new[]{
            valid with{Id=id with{Started=825}}, valid with{Id=id with{Pid=100}},
            valid with{Id=id with{Editor=123}},valid with{Id=id with{Tab="other"}},
            valid with{Id=id with{Window=120}},valid with{Text="新内容"},
            valid with{Start=1},valid with{Start=1,End=1}
        };
        foreach(var changed in mutations)
        {
            try {DocumentGuard.Check(id,changed,"春\n天");throw new Exception("changed identity accepted");}
            catch(Refused){}
        }
        Assert(true,"reject PID reuse, wrong editor, tab, process, window, changed contents, selection and caret");
        try {DocumentGuard.Check(id,valid with{Focused=false},"春\n天");throw new Exception("focus missing");}
        catch(Takeover){}
        Assert(true,"unfocused editor never accepts input");
        var keys=new StopGesture();
        Assert(!keys.DoubleEscape(true,100)&&!keys.DoubleEscape(true,110)&&!keys.DoubleEscape(false,180)&&keys.DoubleEscape(true,340),"double Escape, ignores key repeat");
        keys.DoubleEscape(false,350); keys.DoubleEscape(true,500);keys.DoubleEscape(false,590);
        Assert(!keys.DoubleEscape(true,1600),"slow Escape pair ignored");

        var editor=new FakeEditor();
        var single=new WritingJob(editor,()=>1,1);
        await single.Start(WritingJob.Sample).WaitAsync(TimeSpan.FromSeconds(4));
        Assert(single.Phase==WritingPhase.Completed && editor.Opens==1 && editor.Created==1 && editor.Text==WritingJob.Sample && editor.Readbacks==5,"four writes plus final readback");
        foreach(string body in new[]{"","\n","a\tb",new string('a',513),string.Join("\n",Enumerable.Repeat("a",13))})
        {
            try {await new WritingJob(editor,()=>0).Start(body);throw new Exception("unvalidated request");}
            catch(ArgumentException){}
        }
        Assert(editor.Opens==1,"invalid requests never launch an app");
        for(int i=0;i<30;i++)
        {
            var blocked=new FakeEditor{Block=true};
            var task=new WritingJob(blocked,()=>0,0);
            var running=task.Start("一\n二");
            await blocked.Ready.Task.WaitAsync(TimeSpan.FromSeconds(4));
            task.Stop();
            blocked.Continue.Set();
            await running.WaitAsync(TimeSpan.FromSeconds(2));
            if(task.Phase!=WritingPhase.Stopped||blocked.Text!="")throw new Exception("stale write dispatched");
        }
        Assert(true,"30/30 in-flight cancellation races with zero stale sends");
        var interrupted=new FakeEditor{Block=true};
        uint tick=1;
        var job=new WritingJob(interrupted,()=>Volatile.Read(ref tick),10);
        var output=job.Start("一\n二");
        await interrupted.Ready.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Volatile.Write(ref tick,2u);
        job.Poll();interrupted.Continue.Set();
        await Task.Delay(120);
        Assert(job.Phase==WritingPhase.Paused && interrupted.Text=="","mouse or key input pauses before send");
        job.Resume();
        await output.WaitAsync(TimeSpan.FromSeconds(3));
        Assert(job.Phase==WritingPhase.Completed && interrupted.Created==1 && interrupted.Text=="一\n二","explicit resume reuses document without duplicated content");
        var altered=new FakeEditor{ChangeAfterWrite=true};
        var mismatch=new WritingJob(altered,()=>0,1);
        await mismatch.Start("甲\n乙");
        Assert(mismatch.Phase==WritingPhase.Error && altered.Text=="甲手动编辑","manual changes preserved");
        var timeout=new FakeEditor{Uncertain=true};
        var uncertain=new WritingJob(timeout,()=>0,1);
        await uncertain.Start("一\n二");
        Assert(uncertain.Phase==WritingPhase.Error&&timeout.Text=="一","no retry after uncertain receipt");
        var initial=new FakeEditor{Text="已有内容"};
        var guarded=new WritingJob(initial,()=>0,1);
        await guarded.Start("替换");
        Assert(guarded.Phase==WritingPhase.Error && initial.Text=="已有内容","nonblank document untouched");
    }
}

sealed class FakeEditor:IEditor
{
    internal string Text="";
    internal bool Block,ChangeAfterWrite,Uncertain;
    internal int Opens,Created,Readbacks;
    internal TaskCompletionSource Ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal ManualResetEventSlim Continue=new();
    public void Open()=>Opens++;
    public void Activate(){}
    public void CreateBlank(Action check){check();Created++;}
    public void Append(string expected,string addition,Action<Action> dispatch)
    {
        if(Block){Ready.TrySetResult();if(!Continue.Wait(4000))throw new TimeoutException();}
        dispatch(()=>Text+=addition);
        if(Uncertain)throw new Refused("timeout");
        if(ChangeAfterWrite)Text+="手动编辑";
    }
    public void Verify(string expected)
    {
        Readbacks++;
        if(Text!=expected)throw new Refused("mismatch");
    }
}
