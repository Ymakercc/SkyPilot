using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace SkyPilot;

internal sealed class CloudSettings
{
    internal string Key = "";
    internal string Model = "gpt-5.4-mini";
    internal bool LocalProxy;

    internal string ResolveKey()
    {
        if(Key.Length!=0)return Key;
        var key=Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if(string.IsNullOrWhiteSpace(key))
            key=Environment.GetEnvironmentVariable("OPENAI_API_KEY",EnvironmentVariableTarget.User);
        return key?.Trim()??"";
    }

    internal static HttpClient Client(bool proxy)
    {
        var handler=new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false };
        if(proxy)handler.Proxy=new WebProxy("http://127.0.0.1:10808");
        return new HttpClient(handler) { Timeout=TimeSpan.FromSeconds(45), MaxResponseContentBufferSize=512*1024 };
    }
}

internal sealed class AssistantError(string message) : Exception(message);
internal record Suggestion(string Action,string Text);

internal static class Cloud
{
    private const string Instructions="""
        你是中文桌面助手。只能返回建议，不能声称已操作或看到桌面。
        用户要求写诗、起草或在记事本中写字时，action 为 draft，text 为纯正文，最多 12 行，每行非空，总计不超过 512 字符。
        只有询问内置练习窗口的设置入口时，action 为 guide，提示点击右上角齿轮。
        其他请求用 reply 简短回答。不能执行命令、操作网站、读取文件或打开链接。
        """;

    internal static async Task<Suggestion> Ask(CloudSettings settings,string text,CancellationToken ct)
    {
        using var client=CloudSettings.Client(settings.LocalProxy);
        return await Send(client,settings.ResolveKey(),settings.Model,text,ct);
    }

    internal static async Task<Suggestion> Send(HttpClient client,string key,string model,string text,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(key)) throw new AssistantError("请点右上角齿轮配置 API 密钥。文字尚未发送。");
        if(string.IsNullOrWhiteSpace(model)||key.Any(char.IsWhiteSpace)) throw new AssistantError("请检查密钥与模型 ID。");
        if(string.IsNullOrWhiteSpace(text)||text.Length>512) throw new AssistantError("请输入 1 至 512 字符的指令。");
        var schema=new {
            type="object",additionalProperties=false,required=new[]{"action","text"},
            properties=new { action=new {type="string",@enum=new[]{"draft","guide","reply"}},text=new {type="string"} }
        };
        using var request=new HttpRequestMessage(HttpMethod.Post,"https://api.openai.com/v1/responses");
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
        request.Content=JsonContent.Create(new {
            model,store=false,instructions=Instructions,input=text,max_output_tokens=1800,
            text=new {format=new {type="json_schema",name="desktop_suggestion",strict=true,schema}}
        });
        using var response=await client.SendAsync(request,ct);
        if(!response.IsSuccessStatusCode)
            throw new AssistantError((int)response.StatusCode switch {
                401=>"HTTP 401，密钥无效，请检查右上角设置。",
                403 or 404=>"模型不可用，请检查访问权限和模型名称。",
                429=>"HTTP 429，请检查 API 额度或稍后重试。",
                400=>"HTTP 400，请检查模型是否支持结构化输出。",
                var n=>$"服务返回 HTTP {n}，未执行操作。"
            });
        var raw=await response.Content.ReadAsStringAsync(ct);
        ct.ThrowIfCancellationRequested();
        try { return Parse(raw); }
        catch(Exception ex) when(ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new AssistantError("模型未返回完整、合规的建议，已丢弃。");
        }
    }

    private static Suggestion Parse(string raw)
    {
        using var response=JsonDocument.Parse(raw);
        var root=response.RootElement;
        if(root.GetProperty("status").GetString()!="completed") throw new JsonException();
        string? payload=null;
        foreach(var item in root.GetProperty("output").EnumerateArray())
        {
            string? type=item.GetProperty("type").GetString();
            if(type=="reasoning") continue;
            if(type!="message" || payload!=null || item.GetProperty("role").GetString()!="assistant"
                || item.GetProperty("status").GetString()!="completed") throw new JsonException();
            var content=item.GetProperty("content");
            if(content.GetArrayLength()!=1 || content[0].GetProperty("type").GetString()!="output_text")
                throw new JsonException();
            payload=content[0].GetProperty("text").GetString()??throw new JsonException();
        }
        using var body=JsonDocument.Parse(payload??throw new JsonException());
        var obj=body.RootElement;
        if(obj.EnumerateObject().Count()!=2) throw new JsonException();
        var action=obj.GetProperty("action").GetString();
        var text=obj.GetProperty("text").GetString();
        if(action is not ("draft" or "guide" or "reply") || string.IsNullOrWhiteSpace(text)
            || text.Length>2048 || text.Any(c=>char.IsControl(c)&&c!='\r'&&c!='\n'))throw new JsonException();
        if(action=="draft")
        {
            var lines=DocumentGuard.Normalize(text).Split('\n');
            if(text.Length>512||lines.Length>12||lines.Any(string.IsNullOrWhiteSpace))throw new JsonException();
        }
        return new(action,text);
    }
}
