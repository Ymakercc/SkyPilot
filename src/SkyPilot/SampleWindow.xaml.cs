using System.Windows;
using System.Windows.Input;
namespace SkyPilot;

public partial class SampleWindow : Window
{
    internal const string Intro = "清晨，湖面升起一层薄雾。\n沿着岸边向前走，松林深处传来两声鸟鸣。\n我想把今天的风，写成一首短诗。";
    internal SampleWindow()
    {
        InitializeComponent();
        Body.Text = Intro;
    }
    internal void Display(bool search)
    {
        Tab.Text = search ? "独立浏览器 · 搜索" : "无标题 · 记事本";
        MenuLabel.Text = search ? "←　 →　　模拟浏览器" : "文件　　 编辑　　 查看";
        Heading.Text = search ? "OpenAI" : "春风";
        Meta.Text = search ? "模拟搜索结果　 ·　 未联网" : "新建示例文档　 ·　 四行诗";
        Body.Text = search ? "OpenAI\nopenai.com\n已找到与 OpenAI 相关的示例结果。" :
            "风把柳枝吹成信笺，\n一行新绿落在窗前。\n燕子衔来昨夜的雨，\n轻轻点醒三月的田。";
        Result.Text = search ? "本地搜索示例" : "已写入 4 行示例";
    }
    private void Settings(object sender,RoutedEventArgs e)
    {
        Body.FontSize = Body.FontSize == 16 ? 19 : 16;
        Result.Text = Body.FontSize == 19 ? "已切换到大号正文" : "已恢复默认字号";
    }
    private void DragBar(object sender, MouseButtonEventArgs e){ if(e.LeftButton==MouseButtonState.Pressed) DragMove(); }
    private void ExitSample(object sender,RoutedEventArgs e) => Close();
}
