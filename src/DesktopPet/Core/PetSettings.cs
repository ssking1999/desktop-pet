using System;
using System.Collections.Generic;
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
    public ReminderSettings Reminders { get; set; } = new();
    public PomodoroSettings Pomodoro { get; set; } = new();
    public FoodBoxSettings FoodBox { get; set; } = new();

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
        Reminders ??= new();
        Reminders.Water ??= new();
        Reminders.Stand ??= new();
        Reminders.Hourly ??= new();
        Reminders.ShowSeconds = Math.Clamp(Reminders.ShowSeconds, 2, 120);
        Reminders.AwayMinutes = Math.Max(1, Reminders.AwayMinutes);
        Reminders.Water.IntervalMinutes = Math.Max(0.1, Reminders.Water.IntervalMinutes);
        Reminders.Stand.IntervalMinutes = Math.Max(0.1, Reminders.Stand.IntervalMinutes);
        Reminders.Water.Text ??= "";
        Reminders.Stand.Text ??= "";
        Reminders.Hourly.Text ??= "";
        Pomodoro ??= new();
        Pomodoro.WorkMinutes = Math.Clamp(Pomodoro.WorkMinutes, 0.1, 600);
        Pomodoro.BreakMinutes = Math.Clamp(Pomodoro.BreakMinutes, 0.1, 600);
        Pomodoro.LongBreakMinutes = Math.Clamp(Pomodoro.LongBreakMinutes, 0.1, 600);
        Pomodoro.LongBreakEvery = Math.Max(0, Pomodoro.LongBreakEvery);
        Pomodoro.AlertSeconds = Math.Clamp(Pomodoro.AlertSeconds, 2, 600);
        Pomodoro.StartText ??= "";
        Pomodoro.BreakText ??= "";
        Pomodoro.LongBreakText ??= "";
        Pomodoro.BackToWorkText ??= "";
        FoodBox ??= new();
        FoodBox.BoxSize = Math.Clamp(FoodBox.BoxSize, 32, 400);
        FoodBox.FoodSize = Math.Clamp(FoodBox.FoodSize, 16, 300);
        FoodBox.ReactionSeconds = Math.Clamp(FoodBox.ReactionSeconds, 1, 60);
        FoodBox.Foods ??= new();
        FoodBox.Foods.RemoveAll(f => f is null || string.IsNullOrWhiteSpace(f.Image));
        if (FoodBox.Foods.Count == 0) FoodBox.Foods = FoodBoxSettings.DefaultFoods();
        foreach (var f in FoodBox.Foods) f.Text ??= "";
        Display.Size = Math.Clamp(Display.Size, 32, 512);
        Behavior.IdleMinSeconds = Math.Max(0, Behavior.IdleMinSeconds);
        Behavior.IdleMaxSeconds = Math.Max(Behavior.IdleMinSeconds, Behavior.IdleMaxSeconds);
        Behavior.CrawlSpeedPxPerSec = Math.Clamp(Behavior.CrawlSpeedPxPerSec, 0, 1000);
        Behavior.SleepAfterSeconds = Math.Max(10, Behavior.SleepAfterSeconds);
        Behavior.HungerIntervalMinutes = Math.Max(0.1, Behavior.HungerIntervalMinutes);
        Behavior.HungerText ??= "";
        Behavior.DriveText ??= "";
        Behavior.DriveSpeedPxPerSec = Math.Clamp(Behavior.DriveSpeedPxPerSec, 0, 1000);
        Behavior.PerchChance = Math.Clamp(Behavior.PerchChance, 0, 1);
        Behavior.PerchLeaveChance = Math.Clamp(Behavior.PerchLeaveChance, 0, 1);
        Physics.GravityPxPerSec2 = Math.Clamp(Physics.GravityPxPerSec2, 100, 20000);
        Physics.MaxFallSpeedPxPerSec = Math.Clamp(Physics.MaxFallSpeedPxPerSec, 100, 10000);
        Animation.Fps = Math.Clamp(Animation.Fps, 10, 60);
        Sound.Volume = Math.Clamp(Sound.Volume, 0, 1);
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
    public double DriveSpeedPxPerSec { get; set; } = 60;
    public string DriveText { get; set; } = "我開內線怎麼你了";
    public bool PerchOnWindows { get; set; } = true;   // 會不會跳到作用中視窗的標題列上
    public double PerchChance { get; set; } = 0.5;     // 待機結束時跳上作用中視窗的機率
    public double PerchLeaveChance { get; set; } = 0.15; // 站在視窗上時，待機結束自己跳下去的機率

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

/// <summary>對話泡泡提醒，見 Core/ReminderService.cs。</summary>
public sealed class ReminderSettings
{
    public bool Enabled { get; set; } = true;
    public double ShowSeconds { get; set; } = 8;
    public double AwayMinutes { get; set; } = 5;
    public IntervalReminder Water { get; set; } = new() { IntervalMinutes = 45, Text = "記得喝水喔～" };
    public IntervalReminder Stand { get; set; } = new() { IntervalMinutes = 60, Text = "坐好久了，起來動一動吧！" };
    public HourlyReminder Hourly { get; set; } = new();
}

public sealed class IntervalReminder
{
    public bool Enabled { get; set; } = true;
    public double IntervalMinutes { get; set; } = 60;
    public string Text { get; set; } = "";
}

public sealed class HourlyReminder
{
    public bool Enabled { get; set; } = true;
    public string Text { get; set; } = "{time} 了！";
}

/// <summary>
/// 番茄鐘，見 Core/PomodoroService.cs。從右鍵選單或系統匣開始／停止。
/// 文字可用 {minutes}（這一段幾分鐘）、{count}（已完成幾個番茄）。
/// </summary>
public sealed class PomodoroSettings
{
    public double WorkMinutes { get; set; } = 25;
    public double BreakMinutes { get; set; } = 5;
    public double LongBreakMinutes { get; set; } = 15;
    public int LongBreakEvery { get; set; } = 4;      // 每幾個番茄長休息一次，0 = 不長休息
    public double AlertSeconds { get; set; } = 20;    // 提醒泡泡顯示幾秒（點桌寵可以提早關掉）
    public string StartText { get; set; } = "開始專心！我陪你 {minutes} 分鐘";
    public string BreakText { get; set; } = "休息時間到了！起來動一動～";
    public string LongBreakText { get; set; } = "完成 {count} 個番茄了！好好休息 {minutes} 分鐘";
    public string BackToWorkText { get; set; } = "休息結束，回來專心囉！";
}

/// <summary>
/// 食物工具箱（系統匣「食物工具箱」顯示／隱藏），見 FoodBoxWindow.cs。
/// 圖片在 assets/sprites/food/：box_closed、box_open，以及每種食物的 image 名稱。
/// </summary>
public sealed class FoodBoxSettings
{
    public double BoxSize { get; set; } = 96;          // 工具箱寬度（DIP）
    public double FoodSize { get; set; } = 52;         // 食物圖最長邊（DIP）
    public double ReactionSeconds { get; set; } = 4;   // 吃完的反應（嘔吐／愉悅）持續幾秒
    public List<FoodItem> Foods { get; set; } = DefaultFoods();

    public static List<FoodItem> DefaultFoods() => new()
    {
        new() { Image = "chicken",  Name = "烤雞", Text = "兩隻腳誰要吃啊，狗都不吃", Reaction = "vomit", FillsHunger = false },
        new() { Image = "ramen",    Name = "拉麵", Text = "再來一碗",               Reaction = "yummy", FillsHunger = true },
        new() { Image = "xiangyan", Name = "相演", Text = "每樣都先上一份",          Reaction = "yummy", FillsHunger = true },
        new() { Image = "cilantro", Name = "香菜", Text = "拿遠一點",               Reaction = "vomit", FillsHunger = false },
    };
}

public sealed class FoodItem
{
    public string Image { get; set; } = "";       // assets/sprites/food/<image>.png
    public string Name { get; set; } = "";        // 滑鼠停在食物上顯示的名稱
    public string Text { get; set; } = "";        // 吃下去說的話
    public string Reaction { get; set; } = "yummy"; // vomit = 嘔吐、其他 = 太美味了
    public bool FillsHunger { get; set; } = true;   // 吃了會不會飽（不好吃的吐掉了，還是會餓）

    public PetState ReactionState =>
        string.Equals(Reaction, "vomit", StringComparison.OrdinalIgnoreCase) ? PetState.Vomit : PetState.Yummy;
}

/// <summary>音效，檔案在 assets/sounds/，見 Services/SoundService.cs。</summary>
public sealed class SoundSettings
{
    public bool Enabled { get; set; } = true;
    public double Volume { get; set; } = 0.5;   // 0～1
    public bool Snore { get; set; } = true;     // 睡覺時打呼（循環播放，嫌吵可以單獨關掉）
}
