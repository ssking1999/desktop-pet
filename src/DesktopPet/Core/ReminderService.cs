using System;

namespace DesktopPet.Core;

/// <summary>
/// 對話泡泡提醒：喝水、久坐、整點報時。只負責「什麼時候該說什麼」，顯示由 MainWindow 負責。
///
/// 規則：
/// - 使用者閒置 ≥ awayMinutes 視為離開座位：久坐計時歸零、喝水計時暫停、整點不報
/// - 該提醒時桌寵在睡覺 → 這次跳過（計時重來），不會醒來後一次補一堆
/// - 該提醒時桌寵正被拖著或在空中 → 等它落地再說
/// - 整點報時不在深夜時段報；晚了超過 5 分鐘就不報了
/// </summary>
public sealed class ReminderService
{
    private const double HourlyLateLimitSeconds = 5 * 60;

    private double _waterSeconds;   // 使用者在座位上的累計秒數（喝水）
    private double _standSeconds;   // 使用者連續在座位上的秒數（久坐）
    private int _lastHour = -1;     // 上次看到的小時，換小時就報時
    private DateTime? _hourlyDue;   // 待報的整點時間

    private string _pending = "";   // 該說但桌寵還沒空的話

    /// <summary>
    /// 每幀呼叫。回傳這一幀要說的話（沒有就回傳 null）。
    /// canSpeak：桌寵醒著、在地上（可以馬上說）；asleep：桌寵在睡覺（這次的提醒直接跳過）。
    /// </summary>
    public string? Update(ReminderSettings s, BehaviorSettings behavior, double dt, DateTime now,
                          double userIdleSeconds, bool canSpeak, bool asleep)
    {
        if (!s.Enabled)
        {
            _waterSeconds = _standSeconds = 0;
            _pending = "";
            _hourlyDue = null;
            _lastHour = now.Hour;
            return null;
        }

        bool present = userIdleSeconds < s.AwayMinutes * 60;
        if (present)
        {
            _waterSeconds += dt;
            _standSeconds += dt;
        }
        else
        {
            _standSeconds = 0; // 離開座位一陣子就算有起來動
        }

        // 喝水
        if (s.Water.Enabled && _waterSeconds >= s.Water.IntervalMinutes * 60)
        {
            _waterSeconds = 0;
            Queue(s.Water.Text);
        }
        else if (!s.Water.Enabled)
        {
            _waterSeconds = 0;
        }

        // 久坐
        if (s.Stand.Enabled && _standSeconds >= s.Stand.IntervalMinutes * 60)
        {
            _standSeconds = 0;
            Queue(s.Stand.Text);
        }
        else if (!s.Stand.Enabled)
        {
            _standSeconds = 0;
        }

        // 整點報時：第一次只記錄目前小時，不報
        if (_lastHour < 0) _lastHour = now.Hour;
        if (now.Hour != _lastHour)
        {
            _lastHour = now.Hour;
            if (s.Hourly.Enabled && present && !behavior.IsNight(now))
                _hourlyDue = now.Date.AddHours(now.Hour);
        }
        if (_hourlyDue is { } due && (now - due).TotalSeconds > HourlyLateLimitSeconds)
            _hourlyDue = null;

        if (asleep)
        {
            _pending = "";
            _hourlyDue = null;
            return null;
        }
        if (!canSpeak) return null;

        string text = _pending;
        _pending = "";
        if (_hourlyDue is { } hour)
        {
            _hourlyDue = null;
            text = Join(text, s.Hourly.Text.Replace("{time}", hour.ToString("H:mm")).Replace("{hour}", hour.Hour.ToString()));
        }
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private void Queue(string text) => _pending = Join(_pending, text);

    // 同時到期的提醒合成一句，用換行分開
    private static string Join(string a, string b) =>
        string.IsNullOrWhiteSpace(a) ? b : string.IsNullOrWhiteSpace(b) ? a : a + "\n" + b;
}
