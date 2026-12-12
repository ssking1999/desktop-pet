using System;
using System.Windows;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace DesktopPet.Services;

/// <summary>
/// 螢幕資訊。WinForms 給的是實體像素，這裡換算成 WPF 的 DIP。
/// 注意：目前用單一 DPI 比例換算，各螢幕縮放比例不同時位置可能有偏差（第 2 期處理 Per-Monitor DPI）。
/// </summary>
public static class ScreenService
{
    public static Rect WorkAreaAt(double xDip, double yDip, double scale)
    {
        var pt = new Drawing.Point((int)Math.Round(xDip * scale), (int)Math.Round(yDip * scale));
        var r = WinForms.Screen.FromPoint(pt).WorkingArea;
        return new Rect(r.Left / scale, r.Top / scale, r.Width / scale, r.Height / scale);
    }

    public static Point CursorDip(double scale)
    {
        var p = WinForms.Cursor.Position;
        return new Point(p.X / scale, p.Y / scale);
    }
}
