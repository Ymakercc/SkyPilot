using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Windows;

namespace SkyPilot;
public partial class ProbeWindow : Window
{
    private readonly CancellationTokenSource lifetime = new();
    public ProbeWindow()
    {
        InitializeComponent();
        Closed += (_,_) => { lifetime.Cancel(); KeyField.Clear(); lifetime.Dispose(); };
    }

    private async void NetworkClick(object sender,RoutedEventArgs e) => await Run(false);
    private async void ModelClick(object sender,RoutedEventArgs e) => await Run(true);

    private async Task Run(bool model)
    {
        string? key = model ? KeyField.Password.Trim() : null;
        if (model && string.IsNullOrEmpty(key)) key=Environment.GetEnvironmentVariable("OPENAI_API_KEY")?.Trim();
        if (model) KeyField.Clear();
        Ping.IsEnabled=SendTest.IsEnabled=LocalProxy.IsEnabled=ModelId.IsEnabled=KeyField.IsEnabled=false;
        Report.Text="正在连接 OpenAI…";
        using var handler=new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false };
        if (LocalProxy.IsChecked==true) handler.Proxy=new WebProxy("http://127.0.0.1:10808");
        using var client=new HttpClient(handler) { Timeout=TimeSpan.FromSeconds(20) };
        try { Report.Text=await ApiProbe.Check(client,model,key,ModelId.Text.Trim(),lifetime.Token); }
        catch(OperationCanceledException){ Report.Text="检测已取消或超时。"; }
        catch(HttpRequestException){ Report.Text="连接失败。请检查网络、代理及证书后重试。"; }
        catch(Exception){ Report.Text="未能验证响应，请检查密钥格式与模型 ID。"; }
        finally { Ping.IsEnabled=SendTest.IsEnabled=LocalProxy.IsEnabled=ModelId.IsEnabled=KeyField.IsEnabled=true; }
    }
}

internal static class ApiProbe
{
    internal static async Task<string> Check(HttpClient client,bool model,string? key,string id,CancellationToken ct)
    {
        if (model && string.IsNullOrWhiteSpace(key)) return "缺少 API 密钥，未发出模型请求。";
        if (model && string.IsNullOrWhiteSpace(id)) return "请填写可用的模型 ID。";
        using var request=new HttpRequestMessage(model?HttpMethod.Post:HttpMethod.Get,
            model?"https://api.openai.com/v1/responses":"https://api.openai.com/v1/models");
        if (model)
        {
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
            request.Content=JsonContent.Create(new {model=id,input="Reply OK.",store=false,max_output_tokens=64});
        }
        using var response=await client.SendAsync(request,ct);
        int status=(int)response.StatusCode;
        if (!model && status is 200 or 401) return $"网络可达（HTTP {status}）。尚未验证密钥或模型权限。";
        if (!response.IsSuccessStatusCode) return status switch {
            401 => "HTTP 401，密钥未通过验证。",
            403 => "HTTP 403，服务拒绝访问。请检查权限及可用地区。",
            404 => "HTTP 404，请检查模型名称和访问权限。",
            429 => "HTTP 429，请检查 API 额度和速率限制。",
            _ => $"HTTP {status}，检测未通过。"
        };
        if (!model) return $"HTTP {status}，响应不符合预期。";
        using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root=json.RootElement;
        if(root.GetProperty("status").GetString()=="completed" &&
            root.GetProperty("output").EnumerateArray().Any(item=>
                item.TryGetProperty("content",out var parts) &&
                parts.EnumerateArray().Any(part=>part.TryGetProperty("text",out var text) &&
                    !string.IsNullOrWhiteSpace(text.GetString()))))
            return "模型已返回文本。已验证 Responses API，未测试桌面操作。";
        return "接口已响应，但未返回完整文本。请检查模型与输出限制。";
    }
}
