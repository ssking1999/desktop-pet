using System;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace DesktopPet.Core;

/// <summary>對應 config/settings.json。檔案不存在或格式錯誤時使用預設值。</summary>
public sealed class PetSettings
{
    public DisplaySettings Display { get; set; } = new();
    public BehaviorSettings Behavior { get; set; } = new();
    public PhysicsSettings Physics { get; set; } = new();
    public AnimationSettings Animation { get; set; } = new();
    public SoundSettings Sound { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>啟動時用：讀不到或格式錯誤就用預設值。</summary>
    public static PetSettings Load(string path) => TryLoad(path, out _) ?? new PetSettings();

    /// <summary>
    /// 讀取設定。檔案不存在時回傳預設值；格式錯誤或讀取失敗回傳 null（呼叫端保留舊設定）。
    /// fileLocked 表示檔案暫時被其他程式占用，可以稍後重試。
    /// </summary>
    public static PetSettings? TryLoad(string path, out bool fileLocked)
    {
        fileLocked = false;
        if (!File.Exists(path)) return new PetSettings();
        try
        {
            var settings = JsonSerializer.Deserialize<PetSettings>(File.ReadAllText(path), JsonOptions);
            settings?.Sanitize();
            return settings;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            fileLocked = true;
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>把明顯不合理的數值拉回可用範圍，避免玩家改壞設定導致桌寵消失或當掉。</summary>
    private void Sanitize()
    {
        Display ??= new();
        Behavior ??= new();
        Physics ??= new();
        Animation ??= new();
        Sound ??= new();
        Display.Size = Math.Clamp(Display.Size, 32, 512);
        Behavior.IdleMinSeconds = Math.Max(0, Behavior.IdleMinSeconds);
        Behavior.IdleMaxSeconds = Math.Max(Behavior.IdleMinSeconds, Behavior.IdleMaxSeconds);
        Behavior.CrawlSpeedPxPerSec = Math.Clamp(Behavior.CrawlSpeedPxPerSec, 0, 1000);
        Behavior.SleepAfterSeconds = Math.Max(10, Behavior.SleepAfterSeconds);
        Behavior.HungerIntervalMinutes = Math.Max(0.1, Behavior.HungerIntervalMinutes);
        Behavior.HungerText ??= "";
        Physics.GravityPxPerSec2 = Math.Clamp(Physics.GravityPxPerSec2, 100, 20000);
        Physics.MaxFallSpeedPxPerSec = Math.Clamp(Physics.MaxFallSpeedPxPerSec, 100, 10000);
        Animation.Fps = Math.Clamp(Animation.Fps, 10, 60);
    }
}

public sealed class DisplaySettings
{
    public double Size { get; set; } = 128;
    public bool ShowShadow { get; set; } = true;
}

public sealed class BehaviorSettings
{
    public double IdleMinSeconds { get; set; } = 5;
    public double IdleMaxSeconds { get; set; } = 20;
    public double CrawlSpeedPxPerSec { get; set; } = 40;
    public double CrawlMaxSeconds { get; set; } = 10;
    public double DragThresholdPx { get; set; } = 4;
    public double SleepAfterSeconds { get; set; } = 3600;
    public string NightStart { get; set; } = "23:30";
    public string NightEnd { get; set; } = "07:00";
    public double HungerIntervalMinutes { get; set; } = 10;
    public string HungerText { get; set; } = "我想吃相演";

    /// <summary>現在是否在深夜時段（可跨午夜，例如 23:30～07:00）。起訖相同表示停用。</summary>
    public bool IsNight(DateTime now)
    {
        if (!TryParse(NightStart, out var start) || !TryParse(NightEnd, out var end) || start == end) return false;
        var t = now.TimeOfDay;
        return start < end ? t >= start && t < end : t >= start || t < end;
    }

    private static bool TryParse(string s, out TimeSpan value) =>
        TimeSpan.TryParseExact(s, @"h\:mm", CultureInfo.InvariantCulture, out value);
}

public sealed class PhysicsSettings
{
    public double GravityPxPerSec2 { get; set; } = 2400;
    public double MaxFallSpeedPxPerSec { get; set; } = 1800;
    public bool LandingSquash { get; set; } = true;
}

public sealed class AnimationSettings
{
    public int Fps { get; set; } = 30;
}

public sealed class SoundSettings
{
    public bool Enabled { get; set; }
    public double Volume { get; set; } = 0.5;
}
