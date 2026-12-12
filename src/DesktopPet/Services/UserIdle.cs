using System;
using System.Runtime.InteropServices;

namespace DesktopPet.Services;

/// <summary>使用者多久沒碰鍵盤滑鼠（整個系統，不只桌寵）。</summary>
public static class UserIdle
{
    public static double Seconds()
    {
        var info = new NativeMethods.LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<NativeMethods.LASTINPUTINFO>() };
        if (!NativeMethods.GetLastInputInfo(ref info)) return 0;
        uint now = unchecked((uint)Environment.TickCount);
        return unchecked(now - info.dwTime) / 1000.0;
    }
}
