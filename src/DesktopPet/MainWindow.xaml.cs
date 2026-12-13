using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopPet.Behaviors;
using DesktopPet.Core;
using DesktopPet.Services;

namespace DesktopPet;

/// <summary>
/// 桌寵視窗：負責主迴圈、滑鼠輸入與繪製。行為邏輯在 Core/StateMachine 和 Behaviors/。
///
/// 座標：
/// - 寵物位置（_pet.X/Y）是腳底中心的實體像素
/// - 視窗內部（Canvas）用 DIP，換算比例是視窗目前所在螢幕的 DPI（_windowScale）
/// - 視窗位置用 SetWindowPos 直接設實體像素，避開 WPF 在多螢幕不同 DPI 時的座標換算問題
/// </summary>
public partial class MainWindow : Window
{
    // sprite 是 256x256，腳底基準點在 (128, 240)，見 docs/美術規格.md
    private const double SpriteCanvas = 256, SpriteAnchorY = 240;

    // 視窗相對角色大小的比例，多出來的空間給特效用
    private const double WindowWidthRatio = 1.6, WindowHeightRatio = 1.5;

    // 角色圖 alpha 超過這個值才算「點在角色身上」，半透明的邊緣可以點穿
    private const byte HitAlphaThreshold = 40;

    private readonly AnimationLibrary _animations;
    private readonly Pet _pet;
    private readonly StateMachine _machine;
    private readonly ReminderService _reminders = new();
    private readonly PomodoroService _pomodoro = new();
    private string _reminderText = "";
    private double _reminderLeft;  // 提醒泡泡還要顯示幾秒
    private readonly SoundService _sounds = new(Path.Combine(AppContext.BaseDirectory, "assets", "sounds"));
    private bool _reminderHop;     // 這次 Click 是提醒造成的（播「叮」不播「啵」）
    private bool _hungrySpeaking;  // 上一幀是否正在喊餓（偵測開始喊的那一刻）
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();
    private PetSettings _settings;
    private double _lastTick;
    private double _time;          // 給程式動畫（呼吸、晃動）用的時間
    private double _windowScale = 1;
    private IntPtr _hwnd;
    private int _windowLeftPx, _windowTopPx;
    private bool _clickThrough;
    private bool _pressed;
    private Point _pressCursor;

    public MainWindow(PetSettings settings, AnimationLibrary animations)
    {
        InitializeComponent();
        _settings = settings;
        _animations = animations;

        _pet = new Pet(settings, new Animator(animations), ScreenService.MonitorAt, ScreenService.CursorPx, UserIdle.Seconds,
            new WindowService());
        _machine = new StateMachine(_pet);
        _machine.StateChanged += OnStateChanged;
        _sounds.Apply(settings.Sound);
        ApplyLayout();

        // 從主螢幕右上方掉下來（主螢幕一定包含 (0,0)）
        var primary = ScreenService.MonitorAt(0, 0);
        _pet.X = primary.WorkArea.Right - Size * 1.5 * primary.Scale;
        _pet.Y = primary.WorkArea.Top + Size * primary.Scale;
        _machine.Start(PetState.Fall);

        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = FrameInterval };
        _timer.Tick += (_, _) => Tick();

        SourceInitialized += OnSourceInitialized;
        DpiChanged += (_, e) => _windowScale = e.NewDpi.DpiScaleX;
        Loaded += (_, _) =>
        {
            _clock.Start();
            _lastTick = 0;
            _timer.Start();
        };
    }

    // ---------- 版面（DIP） ----------

    private double Size => _settings.Display.Size;
    private TimeSpan FrameInterval => TimeSpan.FromMilliseconds(1000.0 / _settings.Animation.Fps);
    private double SpriteLeft => Size * (WindowWidthRatio - 1) / 2;
    private double SpriteTop => Size * (WindowHeightRatio - 1);
    private double SpriteAnchorLocalY => Size * SpriteAnchorY / SpriteCanvas; // sprite 內的腳底 Y
    private double AnchorX => SpriteLeft + Size / 2;                          // 視窗內的腳底
    private double AnchorY => SpriteTop + SpriteAnchorLocalY;

    private void ApplyLayout()
    {
        Width = Size * WindowWidthRatio;
        Height = Size * WindowHeightRatio;

        Sprite.Width = Sprite.Height = Size;
        Canvas.SetLeft(Sprite, SpriteLeft);
        Canvas.SetTop(Sprite, SpriteTop);

        Shadow.Width = Size * 0.5;
        Shadow.Height = Size * 0.07;
        Canvas.SetLeft(Shadow, AnchorX - Shadow.Width / 2);
        Canvas.SetTop(Shadow, AnchorY - Shadow.Height / 2);
    }

    // ---------- 給系統匣、右鍵選單、設定檔監看用 ----------

    public bool IsSleeping => _machine.Current == PetState.Sleep;

    public void ToggleSleep()
    {
        if (_machine.Current == PetState.Sleep)
        {
            _machine.Change(PetState.WakeUp);
        }
        else if (_machine.Current is (PetState.Idle or PetState.Crawl or PetState.Click or PetState.WakeUp or PetState.Hungry or PetState.Drive or PetState.Focus or PetState.Vomit or PetState.Yummy) && _pet.OnGround)
        {
            _pet.ForcedSleep = true;
            _machine.Change(PetState.Sleep);
        }
    }

    public bool IsDriving => _machine.Current == PetState.Drive;

    /// <summary>開車／停車（停車時像睡醒一樣爬起來）。</summary>
    public void ToggleDrive()
    {
        if (_machine.Current == PetState.Drive)
            _machine.Change(PetState.WakeUp);
        else if (_machine.Current is not (PetState.Drag or PetState.Fall) && _pet.OnGround)
            _machine.Change(PetState.Drive);
    }

    public bool IsHungry => _pet.IsHungry;

    public void Feed() => _machine.Feed();

    public void SetPetVisible(bool visible)
    {
        if (visible)
        {
            Show();
            _lastTick = _clock.Elapsed.TotalSeconds;
            _timer.Start();
        }
        else
        {
            _timer.Stop();
            _sounds.SetLoop(null);
            Hide();
        }
    }

    public bool SoundEnabled => _settings.Sound.Enabled;

    /// <summary>會不會跳到作用中視窗的標題列上（系統匣可以開關）。</summary>
    public bool PerchOnWindows => _settings.Behavior.PerchOnWindows;

    /// <summary>設定檔存檔後即時套用。</summary>
    public void ApplySettings(PetSettings settings)
    {
        _settings = settings;
        _pet.Settings = settings;
        _timer.Interval = FrameInterval;
        _sounds.Apply(settings.Sound);
        ApplyLayout();
        if (_pet.OnGround) _pet.ClampX();
        Render();
    }

    // ---------- 主迴圈 ----------

    private void Tick()
    {
        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastTick, 0, 0.1); // 卡頓時不要一次跳太遠
        _lastTick = now;
        _time += dt;

        UpdatePomodoro();
        _machine.Update(dt);
        UpdateReminders(dt);
        UpdateSounds();
        _pet.Animator.Update(dt);
        _pet.SquashRemaining = Math.Max(0, _pet.SquashRemaining - dt);
        Render();
        UpdateClickThrough();
    }

    // ---------- 番茄鐘 ----------

    public bool IsPomodoroOn => _pomodoro.Phase != PomodoroPhase.Off;

    /// <summary>給選單顯示：「工作中，剩 12:34」；沒開番茄鐘時是空字串。</summary>
    public string PomodoroStatus
    {
        get
        {
            if (!IsPomodoroOn) return "";
            var left = _pomodoro.Remaining(DateTime.Now);
            string phase = _pomodoro.Phase == PomodoroPhase.Work ? "工作中" : "休息中";
            return $"{phase}，剩 {(int)left.TotalMinutes}:{left.Seconds:00}";
        }
    }

    /// <summary>開始／停止番茄鐘。開始時桌寵坐下來陪你工作（睡著或開車會先爬起來）。</summary>
    public void TogglePomodoro()
    {
        if (IsPomodoroOn)
        {
            _pomodoro.Stop();
            _pet.Focusing = false;
            return;
        }

        var s = _settings.Pomodoro;
        _pomodoro.Start(s, DateTime.Now);
        _pet.Focusing = true;
        Say(FormatPomodoro(s.StartText, s.WorkMinutes), s.AlertSeconds);
        if (_machine.Current is PetState.Sleep or PetState.Drive)
        {
            _pet.ForcedSleep = false;
            _machine.Change(PetState.WakeUp); // 爬起來後回到 Idle，再進入 Focus
        }
    }

    /// <summary>番茄鐘換階段：休息時間到就跳出來提醒；休息結束就回來坐著陪你。</summary>
    private void UpdatePomodoro()
    {
        var s = _settings.Pomodoro;
        var changed = _pomodoro.Update(s, DateTime.Now);
        _pet.Focusing = _pomodoro.Phase == PomodoroPhase.Work;
        if (changed == PomodoroPhase.Break)
        {
            bool isLong = _pomodoro.IsLongBreak;
            Say(FormatPomodoro(isLong ? s.LongBreakText : s.BreakText, isLong ? s.LongBreakMinutes : s.BreakMinutes), s.AlertSeconds);
            JumpOut();
        }
        else if (changed == PomodoroPhase.Work)
        {
            Say(FormatPomodoro(s.BackToWorkText, s.WorkMinutes), s.AlertSeconds);
        }
    }

    private string FormatPomodoro(string text, double minutes) =>
        text.Replace("{minutes}", minutes.ToString("0.#")).Replace("{count}", _pomodoro.Completed.ToString());

    /// <summary>跳起來引起注意（睡著的話會醒來）。</summary>
    private void JumpOut()
    {
        switch (_machine.Current)
        {
            case PetState.Focus or PetState.Idle or PetState.Crawl or PetState.Hungry when _pet.OnGround:
                _reminderHop = true;
                _machine.Change(PetState.Click);
                _reminderHop = false;
                break;
            case PetState.Sleep:
                _pet.ForcedSleep = false;
                _machine.Change(PetState.WakeUp);
                break;
        }
    }

    /// <summary>冒對話泡泡並播音效（預設「叮」，和提醒共用泡泡）。</summary>
    private void Say(string text, double seconds, string? sound = "ding")
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        _reminderText = text;
        _reminderLeft = seconds;
        if (sound is not null) _sounds.Play(sound);
    }

    // ---------- 食物工具箱 ----------

    /// <summary>給食物工具箱擺位置用：腳底（實體像素）和角色大小（實體像素）。</summary>
    public Point PetFootPx => new(_pet.X, _pet.Y);
    public double PetSizePx => _pet.Px(Size);
    public PetSettings Settings => _settings;

    /// <summary>
    /// 食物放開的位置（實體像素）在角色身上就吃下去：說食物的台詞、進入嘔吐或愉悅狀態。
    /// 沒放在角色身上、桌寵被隱藏、在空中或被抓著時回傳 false（食物回到工具箱）。
    /// </summary>
    public bool TryFeedAt(FoodItem food, Point dropPx)
    {
        if (!IsVisible) return false;

        // 角色大約佔 sprite 下方 0.9 的高度；食物圖不小，左右上方多給一點寬容
        double size = _pet.Px(Size), margin = size * 0.15;
        bool hit = dropPx.X >= _pet.X - size * 0.5 - margin && dropPx.X <= _pet.X + size * 0.5 + margin &&
                   dropPx.Y >= _pet.Y - size * 0.95 - margin && dropPx.Y <= _pet.Y + margin;
        if (!hit) return false;

        var reaction = food.ReactionState;
        if (!_machine.Eat(reaction, food.FillsHunger)) return false;
        Say(food.Text, _settings.FoodBox.ReactionSeconds + 1, reaction == PetState.Vomit ? "gogi" : "pop");
        return true;
    }

    /// <summary>提醒到了就跳一下、冒對話泡泡。</summary>
    private void UpdateReminders(double dt)
    {
        var state = _machine.Current;
        bool asleep = state == PetState.Sleep;
        bool canSpeak = !asleep && state is not (PetState.Drag or PetState.Fall) && _pet.OnGround;
        string? text = _reminders.Update(_settings.Reminders, _settings.Behavior, dt, DateTime.Now,
                                         _pet.UserIdleSeconds, canSpeak, asleep);
        if (text is not null)
        {
            _reminderText = text;
            _reminderLeft = _settings.Reminders.ShowSeconds;
            _sounds.Play("ding");
            if (state is PetState.Idle or PetState.Crawl)
            {
                _reminderHop = true;
                _machine.Change(PetState.Click);
                _reminderHop = false;
            }
        }
        else
        {
            _reminderLeft = Math.Max(0, _reminderLeft - dt);
        }
        if (asleep) _reminderLeft = 0;
    }

    // ---------- 音效 ----------

    /// <summary>開發測試用：第一次落地後切到這個狀態（見 App 的 --state 參數）。</summary>
    public PetState? StartState { get; set; }

    private void OnStateChanged(PetState from, PetState to)
    {
        if (from == PetState.Fall && StartState is { } start)
        {
            StartState = null;
            // 不要在切換途中再切換；Focus 要開番茄鐘才待得住
            Dispatcher.BeginInvoke(() => { if (start == PetState.Focus) TogglePomodoro(); else _machine.Change(start); });
        }

        switch (to)
        {
            case PetState.Drag:
                _sounds.Play("gogi");
                break;
            case PetState.Click when !_reminderHop:
                _sounds.Play("pop");
                break;
        }
    }

    /// <summary>持續性的聲音：睡著打呼（Zzz 冒出來後開始）、每次喊餓時肚子咕嚕叫。</summary>
    private void UpdateSounds()
    {
        var state = _machine.Current;
        double t = _machine.TimeInState;
        bool snoring = (state == PetState.Sleep && t > 0.8) || state == PetState.Drive; // 開車也是睡著開的
        _sounds.SetLoop(snoring ? "snore" : null);

        bool speaking = state == PetState.Hungry && HungryBehavior.IsSpeaking(t);
        if (speaking && !_hungrySpeaking) _sounds.Play("growl");
        _hungrySpeaking = speaking;
    }

    private void Render()
    {
        Sprite.Source = _pet.Animator.Frame.Image;
        var state = _machine.Current;
        double t = _machine.TimeInState;

        // 程式動畫：素材只有單格時也能看出動作
        double sx = 1, sy = 1, angle = 0, offsetX = 0, offsetY = 0;
        switch (state)
        {
            case PetState.Idle:
                sy = 1 + 0.015 * Math.Sin(_time * 2 * Math.PI / 2.5);
                break;
            case PetState.Sleep:
                sy = 1 + 0.025 * Math.Sin(_time * 2 * Math.PI / 3.5);
                break;
            case PetState.Crawl:
                offsetY = -Math.Abs(Math.Sin(_time * 2 * Math.PI * 1.5)) * Size * 0.02;
                break;
            case PetState.Drag:
                angle = 5 * Math.Sin(_time * 2 * Math.PI * 2.5);
                break;
            case PetState.Jump:
                // 往上衝時拉長、往下落時稍微壓扁
                double stretch = Math.Clamp(-_pet.Vy / _pet.Px(1500), -1, 1);
                sy = 1 + 0.12 * stretch;
                sx = 1 - 0.06 * stretch;
                break;
            case PetState.WakeUp:
                // 從趴著慢慢撐起來，最後稍微伸展超過一點再回來
                double k = Math.Min(1, t / 0.4);
                sy = 0.85 + 0.15 * k + 0.05 * Math.Sin(k * Math.PI);
                break;
            case PetState.Hungry:
                // 餓到發抖、身體縮起來
                offsetX = Math.Sin(_time * 2 * Math.PI * 9) * Size * 0.006;
                sy = 0.96 + 0.012 * Math.Sin(_time * 2 * Math.PI / 1.6);
                break;
            case PetState.Vomit:
                // 一陣一陣作嘔：縮一下、橫向撐開，加上反胃的抖動
                double heave = Math.Max(0, Math.Sin(t * 2 * Math.PI * 1.3));
                sy = 1 - 0.06 * heave;
                sx = 1 + 0.03 * heave;
                offsetX = Math.Sin(_time * 2 * Math.PI * 11) * Size * 0.005 * heave;
                break;
            case PetState.Yummy:
                // 開心地蹦蹦跳、左右搖
                offsetY = -Math.Abs(Math.Sin(t * 2 * Math.PI * 1.6)) * Size * 0.035;
                offsetX = Math.Sin(t * 2 * Math.PI * 0.8) * Size * 0.015;
                break;
            case PetState.Focus:
                // 慢慢呼吸，加上打字時身體輕輕上下點
                sy = 1 + 0.012 * Math.Sin(_time * 2 * Math.PI / 3);
                offsetY = -Math.Abs(Math.Sin(_time * 2 * Math.PI * 2.2)) * Size * 0.004;
                break;
            case PetState.Drive:
                // 車子圖比較小，放大顯示；路面顛簸上下晃
                sx = sy = DriveBehavior.DisplayScale;
                offsetY = -Math.Abs(Math.Sin(_time * 2 * Math.PI * 1.2)) * Size * 0.012;
                break;
        }
        if (_pet.SquashRemaining > 0)
        {
            double k = _pet.SquashRemaining / Pet.SquashDuration;
            sy *= 1 - 0.15 * k;
            sx *= 1 + 0.10 * k;
        }

        // 以下是 sprite 自己的座標（DIP）。sprite 畫的是面向左，面向右就水平翻轉
        SpriteScale.CenterX = Size / 2;
        SpriteScale.CenterY = SpriteAnchorLocalY;
        SpriteScale.ScaleX = (_pet.FacingRight ? -1 : 1) * sx;
        SpriteScale.ScaleY = sy;

        // 拖曳時以抓住的位置為軸心晃動
        SpriteRotate.CenterX = Size / 2 - _pet.GrabOffset.X / _windowScale;
        SpriteRotate.CenterY = SpriteAnchorLocalY - _pet.GrabOffset.Y / _windowScale;
        SpriteRotate.Angle = angle;
        SpriteTranslate.X = offsetX;
        SpriteTranslate.Y = offsetY;

        bool showShadow = _settings.Display.ShowShadow && state is not (PetState.Drag or PetState.Fall) && _pet.OnGround;
        Shadow.Visibility = showShadow ? Visibility.Visible : Visibility.Hidden;
        Shadow.Width = Size * state switch { PetState.Drive => 1.2, PetState.Focus => 0.75, _ => 0.5 }; // 車子、筆電的影子比較寬
        Canvas.SetLeft(Shadow, AnchorX - Shadow.Width / 2);

        RenderEffect(state, t);
        RenderSpeech(state, t);
        MoveWindow();
    }

    /// <summary>對話泡泡放在頭頂上方，置中。</summary>
    private void RenderSpeech(PetState state, double t)
    {
        // 提醒優先；被抓著或在空中時先藏起來
        string text = "";
        if (_reminderLeft > 0 && state is not (PetState.Drag or PetState.Fall))
            text = _reminderText;
        else if (state == PetState.Hungry && HungryBehavior.IsSpeaking(t))
            text = _settings.Behavior.HungerText;
        else if (state == PetState.Drive && DriveBehavior.IsSpeaking(t))
            text = _settings.Behavior.DriveText;
        if (string.IsNullOrWhiteSpace(text))
        {
            Speech.Visibility = Visibility.Hidden;
            return;
        }

        SpeechText.Text = text;
        SpeechText.FontSize = Math.Max(10, Size * 0.11);

        // 桌寵靠近螢幕邊緣時視窗會有一部分在螢幕外，泡泡要放在「視窗和工作區重疊」的範圍內。
        // 這一幀的視窗位置還沒更新（MoveWindow 在後面），直接用寵物位置推算
        const double edgeMargin = 2, bubbleChrome = 20; // 泡泡左右 padding 8+8、邊框 2+2
        var wa = _pet.WorkArea;
        double windowLeftPx = _pet.X - AnchorX * _windowScale;
        double visibleLeft = Math.Max(0, (wa.Left - windowLeftPx) / _windowScale) + edgeMargin;
        double visibleRight = Math.Min(Width, (wa.Right - windowLeftPx) / _windowScale) - edgeMargin;
        double visibleWidth = Math.Max(0, visibleRight - visibleLeft);
        SpeechText.MaxWidth = BalancedSpeechWidth(text, Math.Floor(Math.Max(Size * 0.5, visibleWidth - bubbleChrome)));

        Speech.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = Speech.DesiredSize;
        Canvas.SetLeft(Speech, Math.Clamp(AnchorX - size.Width / 2, visibleLeft, Math.Max(visibleLeft, visibleRight - size.Width)));
        double headTop = state == PetState.Drive ? 1.05 : 0.93; // 坐在車上頭比較高
        Canvas.SetTop(Speech, Math.Max(0, AnchorY - Size * headTop - size.Height));
        Speech.Visibility = Visibility.Visible;
    }

    private (string Text, double MaxWidth, double FontSize, double Result) _speechWidthCache;

    /// <summary>
    /// 文字會換行時，在不增加行數的前提下把寬度縮到最小，讓每行長度差不多，
    /// 避免最後一行只剩一個字（例如「～」）。結果有快取，泡泡內容不變就不重算。
    /// </summary>
    private double BalancedSpeechWidth(string text, double maxWidth)
    {
        double fontSize = SpeechText.FontSize;
        var c = _speechWidthCache;
        if (c.Text == text && c.MaxWidth == maxWidth && c.FontSize == fontSize) return c.Result;

        var infinite = new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity);
        double Height(double width)
        {
            SpeechText.MaxWidth = width;
            SpeechText.Measure(infinite);
            return SpeechText.DesiredSize.Height;
        }

        double target = Height(maxWidth);
        double oneLine = Height(double.PositiveInfinity);
        double lo = maxWidth * 0.3, hi = maxWidth;
        if (target > oneLine + 0.5) // 有換行才需要平衡
        {
            for (int i = 0; i < 10; i++)
            {
                double mid = (lo + hi) / 2;
                if (Height(mid) <= target + 0.5) hi = mid; else lo = mid;
            }
        }
        double result = Math.Ceiling(hi) + 1;
        _speechWidthCache = (text, maxWidth, fontSize, Math.Min(result, maxWidth));
        return _speechWidthCache.Result;
    }

    /// <summary>
    /// 特效位置以腳底為原點、角色大小為單位，以「面向左」為準（面向右時左右對調）。
    /// </summary>
    private void RenderEffect(PetState state, double t)
    {
        (string name, double x, double y)? fx = state switch
        {
            PetState.Sleep => ("zzz", 0.22, -0.62),
            PetState.Drag => ("hmph", -0.58, -0.62),   // 「GoGi~」比較寬，往左放才不會蓋到頭、也不會超出視窗（左緣 -0.8）
            PetState.Click => ("exclaim", 0.40, -0.82),
            _ => null,
        };
        var image = fx is null ? null : _animations.GetEffect(fx.Value.name);
        if (fx is null || image is null)
        {
            FxImage.Visibility = Visibility.Hidden;
            return;
        }

        double w = image.PixelWidth * Size / SpriteCanvas;
        double h = image.PixelHeight * Size / SpriteCanvas;
        double cx = AnchorX + (_pet.FacingRight ? -fx.Value.x : fx.Value.x) * Size;
        double cy = AnchorY + fx.Value.y * Size;
        double scale = 1, opacity = 1;
        switch (state)
        {
            case PetState.Sleep:
                // 睡著一會兒才慢慢冒出來，上下飄
                opacity = Math.Clamp((t - 0.8) / 0.6, 0, 1);
                cy += Math.Sin(_time * 2 * Math.PI / 2.2) * Size * 0.03;
                break;
            case PetState.Drag:
                cx += Math.Sin(_time * 2 * Math.PI * 6) * Size * 0.01;
                break;
            case PetState.Click:
                // 彈出來：放大到 1.25 倍再縮回
                double k = Math.Min(1, t / 0.18);
                scale = k < 1 ? k * 1.25 : 1 + 0.25 * Math.Max(0, 1 - (t - 0.18) / 0.12);
                break;
        }

        FxImage.Source = image;
        FxImage.Width = w;
        FxImage.Height = h;
        Canvas.SetLeft(FxImage, cx - w / 2);
        Canvas.SetTop(FxImage, cy - h / 2);
        FxScale.CenterX = w / 2;
        FxScale.CenterY = h / 2;
        FxScale.ScaleX = FxScale.ScaleY = scale;
        FxImage.Opacity = opacity;
        FxImage.Visibility = opacity > 0 ? Visibility.Visible : Visibility.Hidden;
    }

    private void MoveWindow()
    {
        if (_hwnd == IntPtr.Zero) return;
        int left = (int)Math.Round(_pet.X - AnchorX * _windowScale);
        int top = (int)Math.Round(_pet.Y - AnchorY * _windowScale);
        if (left == _windowLeftPx && top == _windowTopPx) return;
        _windowLeftPx = left;
        _windowTopPx = top;
        NativeMethods.SetWindowPos(_hwnd, IntPtr.Zero, left, top, 0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
    }

    // ---------- 點穿：只有滑鼠指在角色不透明的地方才接收點擊 ----------

    private void UpdateClickThrough()
    {
        bool solid = _pressed || ContextMenu?.IsOpen == true || IsCursorOverSprite();
        SetClickThrough(!solid);
    }

    private bool IsCursorOverSprite()
    {
        var cursor = ScreenService.CursorPx();
        // 實體像素 → 視窗 DIP → sprite DIP（反推 RenderTransform）→ 圖片像素
        var local = new Point(
            (cursor.X - _windowLeftPx) / _windowScale - SpriteLeft,
            (cursor.Y - _windowTopPx) / _windowScale - SpriteTop);
        var inverse = Sprite.RenderTransform.Inverse;
        if (inverse is null) return false;
        var p = inverse.Transform(local);

        var frame = _pet.Animator.Frame;
        int px = (int)Math.Floor(p.X * frame.Width / Size);
        int py = (int)Math.Floor(p.Y * frame.Height / Size);
        return frame.AlphaAt(px, py) >= HitAlphaThreshold;
    }

    private void SetClickThrough(bool enabled)
    {
        if (_hwnd == IntPtr.Zero || enabled == _clickThrough) return;
        int ex = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
        ex = enabled ? ex | NativeMethods.WS_EX_TRANSPARENT : ex & ~NativeMethods.WS_EX_TRANSPARENT;
        NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, ex);
        _clickThrough = enabled;
    }

    // ---------- 視窗設定 ----------

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        _windowScale = VisualTreeHelper.GetDpi(this).DpiScaleX;

        // 不出現在 Alt+Tab，點桌寵時也不搶走目前視窗的焦點
        int ex = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE,
            ex | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);

        _windowLeftPx = _windowTopPx = int.MinValue; // 強制第一次定位
        Render();
        SetClickThrough(true);
    }

    // ---------- 滑鼠 ----------

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _pressed = true;
        _pressCursor = _pet.Cursor;
        _pet.GrabOffset = new Vector(_pet.X - _pressCursor.X, _pet.Y - _pressCursor.Y);
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_pressed || _machine.Current == PetState.Drag) return;
        if ((_pet.Cursor - _pressCursor).Length >= _settings.Behavior.DragThresholdPx * _windowScale)
            _machine.Change(PetState.Drag);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_pressed) return;
        _pressed = false;
        ReleaseMouseCapture();
        if (_machine.Current != PetState.Drag) _reminderLeft = 0; // 點一下表示「知道了」

        switch (_machine.Current)
        {
            case PetState.Drag:
                _machine.ReleaseDrag();
                break;
            case PetState.Sleep:
            case PetState.Drive:  // 點一下就停車
                _machine.Change(PetState.WakeUp);
                break;
            case PetState.Idle:
            case PetState.Crawl:
            case PetState.Focus:
                _machine.Change(PetState.Click);
                break;
        }
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        // 拖曳中被系統搶走滑鼠（例如按了 Win 鍵），當作放開
        if (!_pressed) return;
        _pressed = false;
        _machine.ReleaseDrag();
    }

    // ---------- 右鍵選單 ----------

    private void ContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)sender;
        foreach (var item in menu.Items)
        {
            if (item is MenuItem { Tag: "sleep" } sleepItem)
                sleepItem.Header = IsSleeping ? "叫醒" : "睡覺";
            else if (item is MenuItem { Tag: "drive" } driveItem)
                driveItem.Header = IsDriving ? "停車" : "開車";
            else if (item is MenuItem { Tag: "pomodoro" } pomodoroItem)
                pomodoroItem.Header = IsPomodoroOn ? $"停止番茄鐘（{PomodoroStatus}）" : "開始番茄鐘";
        }
    }

    private void FeedMenu_Click(object sender, RoutedEventArgs e) => Feed();

    private void SleepMenu_Click(object sender, RoutedEventArgs e) => ToggleSleep();

    private void DriveMenu_Click(object sender, RoutedEventArgs e) => ToggleDrive();

    private void PomodoroMenu_Click(object sender, RoutedEventArgs e) => TogglePomodoro();

    private void ExitMenu_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();
}
