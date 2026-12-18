using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace SkyPilot;

public partial class InkWindow : Window
{
    internal const int PassThrough = 0x20 | 0x80000 | 0x08000000 | 0x80;
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] internal static extern int GetStyle(nint hwnd,int index);
    [DllImport("user32.dll", EntryPoint="SetWindowLongW", SetLastError=true)] private static extern int SetStyle(nint hwnd,int index,int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    internal nint Handle {get;private set;}
    private Point? lastCenter;
    internal InkWindow()
    {
        InitializeComponent();
        SourceInitialized += (_,_) => {
            Handle = new WindowInteropHelper(this).Handle;
            SetStyle(Handle,-20,GetStyle(Handle,-20) | PassThrough);
            if ((GetStyle(Handle,-20)&PassThrough)!=PassThrough) throw new Win32Exception();
            HwndSource.FromHwnd(Handle)?.AddHook(Hook);
        };
    }
    private static nint Hook(nint hwnd,int msg,nint w,nint l,ref bool handled)
    {
        if(msg==0x84) { handled=true; return -1; } // WM_NCHITTEST, HTTRANSPARENT
        if(msg==0x21) { handled=true; return 3; } // WM_MOUSEACTIVATE, MA_NOACTIVATE
        return 0;
    }

    internal void Follow(SampleWindow? sample, bool enabled, bool testing)
    {
        if (!enabled || sample is not {IsVisible:true} || sample.WindowState==WindowState.Minimized ||
            !sample.Gear.IsLoaded || (!testing && !AppOwnsForeground()))
        {
            if (IsVisible) Hide();
            return;
        }
        var gear=sample.Gear;
        var center=gear.PointToScreen(new Point(gear.ActualWidth*.5,gear.ActualHeight*.5));
        var dpi=VisualTreeHelper.GetDpi(sample);
        if (IsVisible && center==lastCenter) return;
        if (!IsVisible) {Left=sample.Left;Top=sample.Top;Show();}
        lastCenter=center;
        // Use physical coordinates and SWP_NOACTIVATE. Rendering never asks Windows for input focus.
        if(!SetWindowPos(Handle,-1,(int)Math.Round(center.X-165.5*dpi.DpiScaleX),
            (int)Math.Round(center.Y-27.5*dpi.DpiScaleY),0,0,0x11)) Hide();
    }
    private static bool AppOwnsForeground()
    {
        var hwnd=GetForegroundWindow();
        return Application.Current.Windows.OfType<Window>().Any(w=>w.IsVisible && new WindowInteropHelper(w).Handle==hwnd);
    }
}
