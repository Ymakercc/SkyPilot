using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using SkyPilot;

partial class Program
{
    private static string Envelope(object payload,string status="completed",string type="output_text")
    {
        var content=new[]{new{type,text=JsonSerializer.Serialize(payload)}};
        return JsonSerializer.Serialize(new {status,output=new object[]{
            new {type="reasoning"},new {type="message",status="completed",role="assistant",content}}});
    }

    static async Task CheckAssistant(string[] args)
    {
        var fake=new Fake();
        using var http=new HttpClient(fake);
        const string prompt="请写一首四行春诗。";
        async Task Denied(string expected,string name,string key="dummy")
        {
            try { await Cloud.Send(http,key,"test",prompt,default);throw new Exception("accepted "+name); }
            catch(AssistantError ex){Assert(ex.Message.Contains(expected),name);}
        }
        await Denied("密钥","no cloud generation without key","");
        Assert(fake.Calls==0,"missing key never contacts server");
        await Denied("401","generation rejects unauthorized request");
        fake.Status=429;
        await Denied("429","rate limit surfaced without retry");
        Assert(fake.Calls==2,"one call per explicit submission");
        fake.Status=200;
        var draft=new {action="draft",text=WritingJob.Sample};
        fake.Response=Envelope(draft);
        var result=await Cloud.Send(http,"dummy","test",prompt,default);
        Assert(result==new Suggestion("draft",WritingJob.Sample),"completed structured draft with reasoning");
        using var body=JsonDocument.Parse(fake.Body!);
        var root=body.RootElement;
        var format=root.GetProperty("text").GetProperty("format");
        Assert(fake.Endpoint=="https://api.openai.com/v1/responses"&&fake.Auth=="Bearer dummy"
            &&!root.GetProperty("store").GetBoolean()&&root.GetProperty("input").GetString()==prompt
            &&format.GetProperty("strict").GetBoolean()&&!format.GetProperty("schema").GetProperty("additionalProperties").GetBoolean()
            &&root.EnumerateObject().Count()==6&&!fake.Body!.Contains("dummy"),"strict text-only request; credentials only in header");
        foreach(var invalid in new[] {
            (Envelope(draft,"incomplete"),"partial response"),(Envelope(draft,type:"refusal"),"refusal"),
            (Envelope(new{action="run",text="x"}),"unknown action"),(Envelope(new{action="draft",text="x",url="x"}),"unexpected field"),
            (Envelope(new{action="draft",text=new string('x',513)}),"oversized draft"),
            (Envelope(new{action="draft",text="a\n\nb"}),"empty line"),("invalid","broken JSON") })
        {
            fake.Response=invalid.Item1;
            await Denied("丢弃","reject "+invalid.Item2);
        }

        int calls=0;
        var slow=new TaskCompletionSource<Suggestion>();
        var speech=new LocalSpeech(args.Length>=3?args[1]:"missing");
        var view=new MainWindow {
            WindowStartupLocation=WindowStartupLocation.Manual,Left=-9000,Top=-9000,ShowActivated=false,ShowInTaskbar=false,
            Speech=speech, Ask=(_,input,ct)=>{
                ++calls;
                return calls==1?slow.Task:Task.FromResult(result);
            },CreateWriter=_=>throw new Exception("unapproved write")
        };
        view.Show();await Task.Delay(100);
        Click(view.AssistantBtn);
        Assert(view.AssistantPanel.IsVisible && !view.Send.IsEnabled && !view.Ink.IsVisible,"assistant opens offline");
        if(args.Length>=3)
        {
            string file=Path.Combine(args[2],"mandarin.wav");
            await view.Listen(file);
            if(view.Request.Text=="")Console.WriteLine(view.AiStatus.Text);
            Assert(view.Request.Text.Contains("记事本")&&view.Request.Text.Contains("春天")&&calls==0,"real offline Mandarin WAV to editable field with no API call");
            var original=view.Request.Text;
            await view.Listen(Path.Combine(args[2],"silence.wav"));
            Assert(view.AiStatus.Text.Contains("没听清")&&view.Request.Text==original,"silence preserves previous text");
            await view.Listen(Path.Combine(args[2],"invalid.wav"));
            Assert(view.AiStatus.Text.Contains("PCM16"),"invalid WAV rejected");
            var work=view.Listen(file);
            Click(view.Dock.Stop);
            await work;
            Assert(view.Request.Text==original && view.AiStatus.Text.Contains("停止"),"cancel speech worker without stale text");
        }
        else
        {
            await view.Listen("missing.wav");
            Assert(view.AiStatus.Text.Contains("缺少"),"missing runtime handled without cloud fallback");
            view.Request.Text=prompt;
        }
        Click(view.Send);Click(view.Send);
        Assert(calls==1&&view.Request.IsReadOnly&&!view.Targets.IsEnabled,"one pending request and locked text");
        Click(view.Dock.Stop);slow.SetResult(result);await Task.Delay(100);
        Assert(view.Answer.Text==""&&!view.UseAnswer.IsEnabled&&view.Send.IsEnabled,"stop rejects late cloud reply");
        Click(view.Send);await Task.Delay(100);
        Assert(!view.Writing&&view.UseAnswer.IsEnabled&&view.Answer.Text.Contains("柳枝"),"cloud output cannot execute writes");
        if(args.Length>0) Snapshot(view,Path.Combine(args[0],"assistant.png"));
        view.Request.Text=prompt+"请用中文。";
        Assert(view.Answer.Text==""&&!view.UseAnswer.IsEnabled,"editing invalidates old suggestion");
        Click(view.Send);Click(view.UseAnswer);
        Assert(view.Writing&&!view.Dock.Action.IsEnabled&&DocumentGuard.Normalize(view.NoteText.Text)==WritingJob.Sample,"explicit draft transfer opens separate approval");
        Click(view.WriteStop);
        Click(view.AssistantBtn);view.Request.Text="只在本地预览";Click(view.LocalDraft);
        Assert(view.Writing&&view.NoteText.Text=="只在本地预览"&&calls==3,"offline preview skips API");
        view.Close();
    }
}
