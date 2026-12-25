using System.Windows;
using System.Windows.Input;
using System.Windows.Automation;

namespace SkyPilot;

public partial class DockWindow : Window
{
    private readonly MainWindow panel;
    internal DockWindow(MainWindow owner)
    {
        panel = owner;
        InitializeComponent();
        PreviewKeyDown += panel.HandleKey;
    }
    internal void Update(string text, bool active, bool paused, bool annotated, bool canStop)
    {
        Status.Content = text;
        Expand.Content = panel.IsVisible ? "\uE70D" : "\uE70E";
        Action.Content = !active ? "\uE720" : paused ? "\uE768" : "\uE769";
        Action.ToolTip = !active ? "模拟转写" : paused ? "继续" : "暂停";
        AutomationProperties.SetName(Action, (string)Action.ToolTip);
        Ink.IsEnabled = annotated;
        Stop.IsEnabled = canStop;
    }
    private void DragBar(object sender, MouseButtonEventArgs e) { if(e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    private void Toggle(object sender,RoutedEventArgs e) => panel.TogglePanel();
    private void Act(object sender,RoutedEventArgs e)
    {
        if(panel.Writing) panel.WriteClick(sender,e);
        else if(panel.Model.Active) panel.MainClick(sender,e);
        else panel.SimulateSpeech(sender,e);
    }
    private void ToggleInk(object sender,RoutedEventArgs e) => panel.InkClick(sender,e);
    private void EndTask(object sender,RoutedEventArgs e) => panel.StopClick(sender,e);
    private void Quit(object sender,RoutedEventArgs e) => panel.Close();
}
