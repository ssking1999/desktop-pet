using System;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace DesktopPet.Services;

/// <summary>系統匣圖示：顯示／隱藏、睡覺／叫醒、離開。雙擊圖示切換顯示。</summary>
public sealed class TrayService : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly Drawing.Icon? _icon;

    public TrayService(MainWindow window, string iconPngPath, Action exit)
    {
        _icon = TryCreateIcon(iconPngPath);

        var toggleVisible = new WinForms.ToolStripMenuItem("隱藏桌寵");
        toggleVisible.Click += (_, _) => window.SetPetVisible(!window.IsVisible);

        var toggleSleep = new WinForms.ToolStripMenuItem("睡覺");
        toggleSleep.Click += (_, _) => window.ToggleSleep();

        var quit = new WinForms.ToolStripMenuItem("離開");
        quit.Click += (_, _) => exit();

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.AddRange(new WinForms.ToolStripItem[] { toggleVisible, toggleSleep, new WinForms.ToolStripSeparator(), quit });
        menu.Opening += (_, _) =>
        {
            toggleVisible.Text = window.IsVisible ? "隱藏桌寵" : "顯示桌寵";
            toggleSleep.Text = window.IsSleeping ? "叫醒" : "睡覺";
            toggleSleep.Enabled = window.IsVisible;
        };

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _icon ?? Drawing.SystemIcons.Application,
            Text = "桌寵",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notifyIcon.DoubleClick += (_, _) => window.SetPetVisible(!window.IsVisible);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _icon?.Dispose();
    }

    /// <summary>從待機圖裁出角色部分，縮成 32x32 當圖示。</summary>
    private static Drawing.Icon? TryCreateIcon(string pngPath)
    {
        try
        {
            using var source = new Drawing.Bitmap(pngPath);
            using var bitmap = new Drawing.Bitmap(32, 32);
            using (var g = Drawing.Graphics.FromImage(bitmap))
            {
                g.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                // 256x256 sprite 中角色大約落在這個方形範圍
                var crop = new Drawing.Rectangle(source.Width * 16 / 256, source.Height * 12 / 256,
                    source.Width * 224 / 256, source.Height * 224 / 256);
                g.DrawImage(source, new Drawing.Rectangle(0, 0, 32, 32), crop, Drawing.GraphicsUnit.Pixel);
            }
            IntPtr handle = bitmap.GetHicon();
            try
            {
                using var temp = Drawing.Icon.FromHandle(handle);
                return (Drawing.Icon)temp.Clone();
            }
            finally
            {
                NativeMethods.DestroyIcon(handle);
            }
        }
        catch (Exception)
        {
            return null;
        }
    }
}
