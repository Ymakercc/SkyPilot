using System.Runtime.InteropServices;
using System.Text;

namespace SkyPilot;

internal static class Windows
{
    private delegate bool Visitor(nint hwnd, nint state);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Visitor callback, nint state);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetWindowText(nint hwnd, StringBuilder text, int n);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attr, out int result, int size);

    internal static List<Target> List()
    {
        var results = new List<Target>();
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == Environment.ProcessId || !IsWindowVisible(hwnd) || GetWindow(hwnd,4) != 0) return true;
            if (DwmGetWindowAttribute(hwnd,14,out int hidden,4) == 0 && hidden != 0) return true;
            var text = new StringBuilder(512);
            if (GetWindowText(hwnd,text,text.Capacity)>0 && text.ToString() != "Program Manager")
                results.Add(new Target(hwnd,pid,text.ToString()));
            return true;
        },0);
        return results;
    }

    internal static bool Matches(Target target)
    {
        if (!IsWindowVisible(target.Handle)) return false;
        GetWindowThreadProcessId(target.Handle, out uint pid);
        var text = new StringBuilder(512);
        return target.Pid == pid && GetWindowText(target.Handle,text,text.Capacity)>0 && text.ToString()==target.Title;
    }
}
