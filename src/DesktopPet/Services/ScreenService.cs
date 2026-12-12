using System;
using System.Runtime.InteropServices;
using System.Windows;
using DesktopPet.Core;

namespace DesktopPet.Services;

/// <summary>
/// 螢幕資訊，全部用實體像素（虛擬桌面座標）。程式以 Per-Monitor V2 執行，
/// 所以每個螢幕各自回報自己的工作區和縮放比例。
/// </summary>
public static class ScreenService
{
    public static MonitorInfo MonitorAt(double x, double y)
    {
        var pt = new NativeMethods.POINT { X = (int)Math.Round(x), Y = (int)Math.Round(y) };
        IntPtr monitor = NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);

        var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
            return new MonitorInfo(SystemParameters.WorkArea, 1);

        double scale = 1;
        if (NativeMethods.GetDpiForMonitor(monitor, NativeMethods.MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0 && dpiX > 0)
            scale = dpiX / 96.0;

        var r = info.rcWork;
        return new MonitorInfo(new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top), scale);
    }

    public static Point CursorPx()
    {
        return NativeMethods.GetCursorPos(out var p) ? new Point(p.X, p.Y) : new Point();
    }
}
