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

    public static PetSettings Load(string path)
    {
        if (!File.Exists(path)) return new PetSettings();
        try
        {
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            };
            return JsonSerializer.Deserialize<PetSettings>(File.ReadAllText(path), options) ?? new PetSettings();
        }
        catch (JsonException)
        {
            return new PetSettings();
        }
    }
}

public sealed class DisplaySettings
{
    public double Size { get; set; } = 128;
    public bool ShowShadow { get; set; } = true;
    public bool StartOnBoot { get; set; }
}

public sealed class BehaviorSettings
{
    public double IdleMinSeconds { get; set; } = 5;
    public double IdleMaxSeconds { get; set; } = 20;
    public double CrawlSpeedPxPerSec { get; set; } = 40;
    public double CrawlMaxSeconds { get; set; } = 10;
    public double DragThresholdPx { get; set; } = 4;
    public double SleepAfterSeconds { get; set; } = 300;
    public string NightStart { get; set; } = "23:30";
    public string NightEnd { get; set; } = "07:00";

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
