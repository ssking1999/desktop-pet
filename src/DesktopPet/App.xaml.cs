using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using DesktopPet.Core;
using DesktopPet.Services;

namespace DesktopPet;

public partial class App : Application
{
    private Mutex? _mutex;
    private bool _ownsMutex;
    private TrayService? _tray;
    private SettingsWatcher? _settingsWatcher;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        // 只允許開一隻
        _mutex = new Mutex(true, "DesktopPet.SingleInstance", out _ownsMutex);
        if (!_ownsMutex)
        {
            Shutdown();
            return;
        }

        string baseDir = AppContext.BaseDirectory;
        string spritesDir = Path.Combine(baseDir, "assets", "sprites");
        string settingsPath = Path.Combine(baseDir, "config", "settings.json");
        try
        {
            var settings = PetSettings.Load(settingsPath);
            var animations = AnimationLibrary.Load(spritesDir);
            var window = new MainWindow(settings, animations);
            var foodBox = new FoodBoxWindow(Path.Combine(spritesDir, "food"), () => window.Settings,
                () => (window.PetFootPx, window.PetSizePx), window.TryFeedAt);
            _tray = new TrayService(window, foodBox, Path.Combine(spritesDir, "idle", "000.png"), settingsPath, Shutdown);
            if (Directory.Exists(Path.GetDirectoryName(settingsPath)))
                _settingsWatcher = new SettingsWatcher(settingsPath, window.ApplySettings);
            // 開發測試用：DesktopPet.exe --state drive，第一次落地後直接切到指定狀態
            int i = Array.IndexOf(e.Args, "--state");
            if (i >= 0 && i + 1 < e.Args.Length && Enum.TryParse<PetState>(e.Args[i + 1], true, out var state))
                window.StartState = state;
            window.Show();
            // 開發測試用：DesktopPet.exe --foodbox，啟動時直接顯示食物工具箱
            if (Array.IndexOf(e.Args, "--foodbox") >= 0)
                Dispatcher.BeginInvoke(foodBox.ShowBox, DispatcherPriority.ContextIdle);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "桌寵啟動失敗", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _settingsWatcher?.Dispose();
        _tray?.Dispose();
        if (_ownsMutex) _mutex?.ReleaseMutex();
        _mutex?.Dispose();
        base.OnExit(e);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.ToString(), "桌寵發生錯誤", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
        Shutdown();
    }
}
