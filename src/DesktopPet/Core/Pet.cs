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
    Hungry,
    Drive,
    Focus,
    Vomit,
    Yummy,
    Jump,
}

/// <summary>某個螢幕的工作區（實體像素）與縮放比例（1.0 = 100%）。</summary>
public readonly record struct MonitorInfo(Rect WorkArea, double Scale);

/// <summary>
/// 桌寵的共用狀態，所有 Behavior 都讀寫這個物件。
/// 位置 (X, Y) 是腳底中心，單位是<b>實體像素</b>（虛擬桌面座標），跨不同縮放比例的螢幕也不會錯位。
/// 設定檔裡的數值（大小、速度、重力）是 DIP，使用時要乘上目前螢幕的 Scale，見 <see cref="Px"/>。
/// </summary>
public sealed class Pet
{
    public const double SquashDuration = 0.15;

    private readonly Func<double, double, MonitorInfo> _monitorAt;
    private readonly Func<Point> _cursor;
    private readonly Func<double> _userIdleSeconds;

    public Pet(PetSettings settings, Animator animator, Func<double, double, MonitorInfo> monitorAt,
        Func<Point> cursor, Func<double> userIdleSeconds, IWindowSurfaces surfaces)
    {
        Settings = settings;
        Animator = animator;
        _monitorAt = monitorAt;
        _cursor = cursor;
        _userIdleSeconds = userIdleSeconds;
        Surfaces = surfaces;
    }

    /// <summary>查詢作用中視窗、視窗上緣位置（站在視窗上用）。</summary>
    public IWindowSurfaces Surfaces { get; }

    /// <summary>設定檔重新載入時會被替換。</summary>
    public PetSettings Settings { get; set; }
    public Animator Animator { get; }
    public Random Random { get; } = new();

    public double X { get; set; }
    public double Y { get; set; }
    public double Vx { get; set; }
    public double Vy { get; set; }

    /// <summary>sprite 預設面向左；true 表示水平翻轉成面向右。</summary>
    public bool FacingRight { get; set; }

    /// <summary>拖曳時「腳底 − 游標」的位移（實體像素），讓角色不會瞬移到游標中心。</summary>
    public Vector GrabOffset { get; set; }

    /// <summary>落地壓扁效果剩餘秒數。</summary>
    public double SquashRemaining { get; set; }

    /// <summary>從選單叫它睡的：使用者動滑鼠也不會自己醒，要點它才醒。</summary>
    public bool ForcedSleep { get; set; }

    /// <summary>被叫醒或互動後，這段時間內不會因為「深夜」而自動睡著。</summary>
    public DateTime NightSleepSuppressedUntil { get; set; }

    /// <summary>肚子餓了，要餵食才會好。</summary>
    public bool IsHungry { get; set; }

    /// <summary>上次吃飽後醒著的累計秒數（睡覺不算），超過設定的間隔就會餓。</summary>
    public double AwakeSecondsSinceFed { get; set; }

    /// <summary>番茄鐘工作時段中：待機、爬行、喊餓時都會改成坐著陪你工作（Focus）。</summary>
    public bool Focusing { get; set; }

    public void Feed()
    {
        IsHungry = false;
        AwakeSecondsSinceFed = 0;
    }

    /// <summary>腳底所在的螢幕。</summary>
    public MonitorInfo Monitor => _monitorAt(X, Y - 1);
    public Rect WorkArea => Monitor.WorkArea;

    // ---------- 站在視窗上（規則見 docs/狀態機.md） ----------

    private WindowSurface _perch;

    /// <summary>正站在上面的視窗；IntPtr.Zero 表示站在螢幕底部（工作列上）。</summary>
    public IntPtr PerchWindow { get; private set; }
    public bool IsPerched => PerchWindow != IntPtr.Zero;

    /// <summary>Jump 狀態要跳上去的視窗。</summary>
    public IntPtr JumpTarget { get; set; }

    /// <summary>自己從視窗跳下去時，這次掉落不要又落回同一個視窗。</summary>
    public IntPtr FallIgnoreWindow { get; set; }

    public void PerchOn(IntPtr hwnd, WindowSurface surface)
    {
        PerchWindow = hwnd;
        _perch = surface;
    }

    public void LeavePerch() => PerchWindow = IntPtr.Zero;

    /// <summary>
    /// 每幀呼叫：視窗移動多少，角色就跟著移動多少。視窗關掉、縮小或不能站了就離開視窗，
    /// 之後各狀態的 CheckGround 會發現腳底懸空而掉下去。
    /// </summary>
    public void FollowPerch()
    {
        if (!IsPerched) return;
        if (!Settings.Behavior.PerchOnWindows || Surfaces.SurfaceOf(PerchWindow, SizePx) is not { } surface)
        {
            LeavePerch();
            return;
        }
        X += surface.Bounds.Left - _perch.Bounds.Left;
        Y += surface.Bounds.Top - _perch.Bounds.Top;
        _perch = surface;
    }

    /// <summary>地面：站在視窗上時是視窗上緣，否則是螢幕工作區底部。</summary>
    public double Ground => IsPerched ? _perch.Top : WorkArea.Bottom;
    public bool OnGround => Math.Abs(Y - Ground) < 1;

    /// <summary>可以走動的左右界：站在視窗上時是視窗寬度，否則是螢幕工作區。</summary>
    public double SurfaceLeft => IsPerched ? _perch.Left : WorkArea.Left;
    public double SurfaceRight => IsPerched ? _perch.Right : WorkArea.Right;

    /// <summary>角色大小（實體像素）。</summary>
    public double SizePx => Px(Settings.Display.Size);

    /// <summary>把設定檔的 DIP 數值換算成目前螢幕的實體像素。</summary>
    public double Px(double dip) => dip * Monitor.Scale;

    /// <summary>角色半寬（實體像素），用來判斷碰到螢幕邊緣。</summary>
    public double HalfWidth => Px(Settings.Display.Size * 0.45);

    public Point Cursor => _cursor();
    public double UserIdleSeconds => _userIdleSeconds();

    /// <summary>把 X 限制在工作區內。回傳 -1 碰到左邊、1 碰到右邊、0 沒碰到。</summary>
    public int ClampX()
    {
        double half = HalfWidth;
        double min = SurfaceLeft + half, max = Math.Max(min, SurfaceRight - half);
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
