using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using DesktopPet.Core;

namespace DesktopPet.Services;

/// <summary>
/// 「站在視窗上」：找作用中的視窗、讀視窗上緣的位置。全部是實體像素（程式是 Per-Monitor V2）。
/// 規則見 docs/狀態機.md 的「站在視窗上」。
/// </summary>
public sealed class WindowService : IWindowSurfaces
{
    // 不能站的視窗類別：桌面、工作列
    private static readonly string[] ShellClasses =
        { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd" };

    private readonly uint _ownProcessId = (uint)Environment.ProcessId;

    public IntPtr ActiveCandidate(double petSizePx)
    {
        IntPtr hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return IntPtr.Zero;

        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == _ownProcessId) return IntPtr.Zero; // 自己的視窗（桌寵、工具箱）

        int style = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_STYLE);
        int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
        if ((style & NativeMethods.WS_CHILD) != 0) return IntPtr.Zero;
        if ((exStyle & (NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE)) != 0) return IntPtr.Zero;

        var className = new StringBuilder(64);
        NativeMethods.GetClassName(hwnd, className, className.Capacity);
        if (Array.IndexOf(ShellClasses, className.ToString()) >= 0) return IntPtr.Zero;

        return SurfaceOf(hwnd, petSizePx) is null ? IntPtr.Zero : hwnd;
    }

    public WindowSurface? SurfaceOf(IntPtr hwnd, double petSizePx)
    {
        if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd) || !NativeMethods.IsWindowVisible(hwnd)) return null;
        if (NativeMethods.IsIconic(hwnd) || NativeMethods.IsZoomed(hwnd)) return null;

        // 被 DWM 藏起來的視窗（例如其他虛擬桌面上的、背景的 UWP 視窗）
        if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return null;

        // 看得到的範圍：Windows 10/11 的視窗四周有看不見的縮放邊框，GetWindowRect 會包含進去
        if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS,
                out NativeMethods.RECT r, Marshal.SizeOf<NativeMethods.RECT>()) != 0 &&
            !NativeMethods.GetWindowRect(hwnd, out r))
            return null;
        if (r.Right - r.Left <= 0 || r.Bottom - r.Top <= 0) return null;

        var bounds = new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        var wa = ScreenService.MonitorAt((r.Left + r.Right) / 2.0, r.Top + 1).WorkArea;

        // 全螢幕（蓋滿整個工作區）的視窗不站
        if (bounds.Left <= wa.Left && bounds.Right >= wa.Right && bounds.Top <= wa.Top) return null;

        double left = Math.Max(bounds.Left, wa.Left), right = Math.Min(bounds.Right, wa.Right);
        if (right - left < petSizePx) return null;               // 太窄站不下
        if (bounds.Top < wa.Top + petSizePx * 0.9) return null;  // 太靠上緣，頭會超出螢幕
        if (bounds.Top > wa.Bottom - petSizePx * 0.3) return null; // 幾乎貼著地面，站上去沒意義

        return new WindowSurface(bounds, left, right);
    }
}
