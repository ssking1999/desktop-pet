using System;
using System.Windows;

namespace DesktopPet.Core;

/// <summary>
/// 視窗上緣可以站的範圍（實體像素）。
/// Bounds 是視窗實際看得到的範圍（用來算視窗移動了多少）；Left/Right 是可以走動的左右界（已和螢幕工作區取交集）。
/// </summary>
public readonly record struct WindowSurface(Rect Bounds, double Left, double Right)
{
    public double Top => Bounds.Top;
}

/// <summary>查詢「站在視窗上」用的視窗資訊，實作在 Services/WindowService.cs。</summary>
public interface IWindowSurfaces
{
    /// <summary>目前作用中的視窗，可以站上去才回傳，否則回傳 IntPtr.Zero。</summary>
    IntPtr ActiveCandidate(double petSizePx);

    /// <summary>視窗現在可以站的範圍；視窗關掉、縮小、最大化、太窄或太靠上緣就回傳 null。</summary>
    WindowSurface? SurfaceOf(IntPtr hwnd, double petSizePx);
}
