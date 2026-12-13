using System;
using System.Diagnostics;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace DesktopPet.Services;

/// <summary>系統匣圖示與選單。雙擊圖示切換顯示。</summary>
public sealed class TrayService : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly Drawing.Icon? _icon;

    public TrayService(MainWindow window, FoodBoxWindow foodBox, string iconPngPath, string settingsPath, Action exit)
    {
        _icon = TryCreateIcon(iconPngPath);

        // 隱藏桌寵時食物工具箱也一起收起來
        void TogglePet()
        {
            if (window.IsVisible) foodBox.HideBox();
            window.SetPetVisible(!window.IsVisible);
        }

        var toggleVisible = new WinForms.ToolStripMenuItem("隱藏桌寵");
        toggleVisible.Click += (_, _) => TogglePet();

        var foodBoxItem = new WinForms.ToolStripMenuItem("食物工具箱");
        foodBoxItem.Click += (_, _) => foodBox.ToggleBox();

        var feed = new WinForms.ToolStripMenuItem("餵食");
        feed.Click += (_, _) => window.Feed();

        var toggleSleep = new WinForms.ToolStripMenuItem("睡覺");
        toggleSleep.Click += (_, _) => window.ToggleSleep();

        var drive = new WinForms.ToolStripMenuItem("開車");
        drive.Click += (_, _) => window.ToggleDrive();

        var pomodoro = new WinForms.ToolStripMenuItem("開始番茄鐘");
        pomodoro.Click += (_, _) => window.TogglePomodoro();

        var perch = new WinForms.ToolStripMenuItem("站在視窗上");
        perch.Click += (_, _) =>
        {
            try
            {
                SettingsWriter.Set(settingsPath, "behavior", "perchOnWindows", !window.PerchOnWindows);
            }
            catch (Exception ex)
            {
                WinForms.MessageBox.Show($"無法寫入設定檔：{ex.Message}", "桌寵",
                    WinForms.MessageBoxButtons.OK, WinForms.MessageBoxIcon.Warning);
            }
        };

        var startup = new WinForms.ToolStripMenuItem("開機時自動啟動");
        startup.Click += (_, _) =>
        {
            try
            {
                StartupService.SetEnabled(!StartupService.IsEnabled);
            }
            catch (Exception ex)
            {
                WinForms.MessageBox.Show($"無法變更開機啟動設定：{ex.Message}", "桌寵",
                    WinForms.MessageBoxButtons.OK, WinForms.MessageBoxIcon.Warning);
            }
        };

        var sound = new WinForms.ToolStripMenuItem("音效");
        sound.Click += (_, _) =>
        {
            try
            {
                // 寫回設定檔，SettingsWatcher 會接著套用
                SettingsWriter.Set(settingsPath, "sound", "enabled", !window.SoundEnabled);
            }
            catch (Exception ex)
            {
                WinForms.MessageBox.Show($"無法寫入設定檔：{ex.Message}", "桌寵",
                    WinForms.MessageBoxButtons.OK, WinForms.MessageBoxIcon.Warning);
            }
        };

        var openSettings = new WinForms.ToolStripMenuItem("開啟設定檔…");
        openSettings.Click += (_, _) =>
        {
            // 用記事本開，避免 .json 沒有關聯程式時打不開；存檔後會自動套用
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{settingsPath}\"") { UseShellExecute = true });
        };

        var quit = new WinForms.ToolStripMenuItem("離開");
        quit.Click += (_, _) => exit();

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.AddRange(new WinForms.ToolStripItem[]
        {
            toggleVisible, feed, foodBoxItem, toggleSleep, drive, pomodoro, new WinForms.ToolStripSeparator(),
            perch, sound, startup, openSettings, new WinForms.ToolStripSeparator(),
            quit,
        });
        menu.Opening += (_, _) =>
        {
            toggleVisible.Text = window.IsVisible ? "隱藏桌寵" : "顯示桌寵";
            toggleSleep.Text = window.IsSleeping ? "叫醒" : "睡覺";
            toggleSleep.Enabled = window.IsVisible;
            drive.Text = window.IsDriving ? "停車" : "開車";
            drive.Enabled = window.IsVisible;
            pomodoro.Text = window.IsPomodoroOn ? $"停止番茄鐘（{window.PomodoroStatus}）" : "開始番茄鐘";
            pomodoro.Enabled = window.IsVisible || window.IsPomodoroOn;
            feed.Text = window.IsHungry ? "餵食（肚子餓了！）" : "餵食";
            feed.Enabled = window.IsVisible;
            foodBoxItem.Checked = foodBox.IsVisible;
            foodBoxItem.Enabled = window.IsVisible;
            startup.Checked = StartupService.IsEnabled;
            sound.Checked = window.SoundEnabled;
            perch.Checked = window.PerchOnWindows;
        };

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _icon ?? Drawing.SystemIcons.Application,
            Text = "桌寵",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notifyIcon.DoubleClick += (_, _) => TogglePet();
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
