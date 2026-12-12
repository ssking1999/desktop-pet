using System;
using System.IO;
using System.Windows.Threading;
using DesktopPet.Core;

namespace DesktopPet.Services;

/// <summary>
/// 監看 settings.json，存檔後自動重新載入，不用重開桌寵。
/// 格式錯誤時保留目前的設定；檔案被編輯器鎖住時會再試幾次。
/// </summary>
public sealed class SettingsWatcher : IDisposable
{
    private const int MaxRetries = 3;

    private readonly string _path;
    private readonly Action<PetSettings> _onChanged;
    private readonly FileSystemWatcher _watcher;
    private readonly DispatcherTimer _debounce;
    private int _retries;

    public SettingsWatcher(string path, Action<PetSettings> onChanged)
    {
        _path = path;
        _onChanged = onChanged;

        // 編輯器存檔常常連續觸發好幾次事件，等 400ms 沒有新事件再讀
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _debounce.Tick += (_, _) => Reload();

        _watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
        };
        _watcher.Changed += (_, _) => Restart();
        _watcher.Created += (_, _) => Restart();
        _watcher.Renamed += (_, _) => Restart(); // 有些編輯器用「寫暫存檔再改名」的方式存檔
        _watcher.EnableRaisingEvents = true;
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _debounce.Stop();
    }

    // FileSystemWatcher 的事件在背景執行緒，切回 UI 執行緒
    private void Restart() => _debounce.Dispatcher.InvokeAsync(() =>
    {
        _retries = 0;
        _debounce.Stop();
        _debounce.Start();
    });

    private void Reload()
    {
        _debounce.Stop();
        var result = PetSettings.TryLoad(_path, out bool fileLocked);
        if (result is not null)
        {
            _onChanged(result);
        }
        else if (fileLocked && ++_retries <= MaxRetries)
        {
            _debounce.Start();
        }
    }
}
