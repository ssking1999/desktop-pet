using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using DesktopPet.Core;

namespace DesktopPet.Services;

/// <summary>
/// 播放 assets/sounds/&lt;名稱&gt;.wav。檔案不存在就安靜略過，所以缺音效不會出錯。
/// 用 WPF MediaPlayer：可以調音量、多個聲音同時播。必須在 UI 執行緒使用。
/// </summary>
public sealed class SoundService
{
    private readonly string _dir;
    private readonly Dictionary<string, MediaPlayer?> _players = new();
    private SoundSettings _settings = new();
    private string? _loopName;

    public SoundService(string soundsDir) => _dir = soundsDir;

    public void Apply(SoundSettings settings)
    {
        _settings = settings;
        if (!settings.Enabled || (_loopName == "snore" && !settings.Snore)) SetLoop(null);
        foreach (var p in _players.Values)
            if (p is not null) p.Volume = settings.Volume;
    }

    /// <summary>播一次（同一個聲音正在播就從頭開始）。</summary>
    public void Play(string name)
    {
        if (!_settings.Enabled || Get(name) is not { } player) return;
        player.Volume = _settings.Volume;
        player.Position = TimeSpan.Zero;
        player.Play();
    }

    /// <summary>設定目前循環播放的聲音；null 表示停止。重複呼叫同一個名稱不會重播。</summary>
    public void SetLoop(string? name)
    {
        if (name is not null && (!_settings.Enabled || (name == "snore" && !_settings.Snore))) name = null;
        if (name == _loopName) return;

        if (_loopName is not null && Get(_loopName) is { } old) old.Stop();
        _loopName = name;
        if (name is not null && Get(name) is { } player)
        {
            player.Volume = _settings.Volume;
            player.Position = TimeSpan.Zero;
            player.Play();
        }
    }

    private MediaPlayer? Get(string name)
    {
        if (_players.TryGetValue(name, out var cached)) return cached;
        MediaPlayer? player = null;
        string path = Path.Combine(_dir, name + ".wav");
        if (File.Exists(path))
        {
            player = new MediaPlayer();
            player.Open(new Uri(path));
            // 循環播放：播完時如果還是目前的循環聲音就從頭再來
            player.MediaEnded += (_, _) =>
            {
                if (_loopName != name) return;
                player.Position = TimeSpan.Zero;
                player.Play();
            };
        }
        _players[name] = player;
        return player;
    }
}
