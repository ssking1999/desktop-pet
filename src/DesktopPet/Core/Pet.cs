using System;
using System.Windows;

namespace DesktopPet.Core;

public enum PetState
{
    Idle,
    Crawl,
    Drag,
    Fall,
    Sleep,
    Click,
    WakeUp,
}

/// <summary>
/// 桌寵的共用狀態，所有 Behavior 都讀寫這個物件。
/// 位置 (X, Y) 是腳底中心，單位是 WPF 的 DIP。
/// </summary>
public sealed class Pet
{
    public const double SquashDuration = 0.15;

    private readonly Func<double, double, Rect> _workAreaAt;
    private readonly Func<Point> _cursor;
    private readonly Func<double> _userIdleSeconds;

    public Pet(PetSettings settings, Animator animator, Func<double, double, Rect> workAreaAt,
        Func<Point> cursor, Func<double> userIdleSeconds)
    {
        Settings = settings;
        Animator = animator;
        _workAreaAt = workAreaAt;
        _cursor = cursor;
        _userIdleSeconds = userIdleSeconds;
    }

    public PetSettings Settings { get; }
    public Animator Animator { get; }
    public Random Random { get; } = new();

    public double X { get; set; }
    public double Y { get; set; }
    public double Vx { get; set; }
    public double Vy { get; set; }

    /// <summary>sprite 預設面向左；true 表示水平翻轉成面向右。</summary>
    public bool FacingRight { get; set; }

    /// <summary>拖曳時「腳底 − 游標」的位移，讓角色不會瞬移到游標中心。</summary>
    public Vector GrabOffset { get; set; }

    /// <summary>落地壓扁效果剩餘秒數。</summary>
    public double SquashRemaining { get; set; }

    /// <summary>從選單叫它睡的：使用者動滑鼠也不會自己醒，要點它才醒。</summary>
    public bool ForcedSleep { get; set; }

    /// <summary>被叫醒或互動後，這段時間內不會因為「深夜」而自動睡著。</summary>
    public DateTime NightSleepSuppressedUntil { get; set; }

    /// <summary>目前所在螢幕的工作區（扣掉工作列）。</summary>
    public Rect WorkArea => _workAreaAt(X, Y - 1);
    public double Ground => WorkArea.Bottom;
    public bool OnGround => Math.Abs(Y - Ground) < 1;

    /// <summary>角色半寬，用來判斷碰到螢幕邊緣。</summary>
    public double HalfWidth => Settings.Display.Size * 0.45;

    public Point Cursor => _cursor();
    public double UserIdleSeconds => _userIdleSeconds();

    /// <summary>把 X 限制在工作區內。回傳 -1 碰到左邊、1 碰到右邊、0 沒碰到。</summary>
    public int ClampX()
    {
        var wa = WorkArea;
        double min = wa.Left + HalfWidth, max = wa.Right - HalfWidth;
        if (X < min) { X = min; return -1; }
        if (X > max) { X = max; return 1; }
        return 0;
    }

    public bool ShouldSleep(DateTime now) =>
        UserIdleSeconds >= Settings.Behavior.SleepAfterSeconds ||
        (Settings.Behavior.IsNight(now) && now >= NightSleepSuppressedUntil);

    public void SuppressNightSleep() => NightSleepSuppressedUntil = DateTime.Now.AddMinutes(10);

    public void TriggerSquash()
    {
        if (Settings.Physics.LandingSquash) SquashRemaining = SquashDuration;
    }
}
