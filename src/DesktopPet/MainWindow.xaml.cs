using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopPet.Core;
using DesktopPet.Services;

namespace DesktopPet;

/// <summary>
/// 桌寵視窗：負責主迴圈、滑鼠輸入與繪製。行為邏輯在 Core/StateMachine 和 Behaviors/。
/// 座標一律是 WPF 的 DIP，寵物位置以「腳底中心」為基準。
/// </summary>
public partial class MainWindow : Window
{
    // sprite 是 256x256，腳底基準點在 (128, 240)，見 docs/美術規格.md
    private const double SpriteCanvas = 256, SpriteAnchorY = 240;

    private readonly PetSettings _settings;
    private readonly Pet _pet;
    private readonly StateMachine _machine;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();
    private double _lastTick;
    private double _time;      // 給程式動畫（呼吸、晃動）用的時間
    private double _dpiScale = 1;
    private bool _pressed;
    private Point _pressCursor;

    public MainWindow(PetSettings settings, AnimationLibrary animations)
    {
        InitializeComponent();
        _settings = settings;

        Width = Height = Size;
        Sprite.Width = Sprite.Height = Size;
        Shadow.Width = Size * 0.5;
        Shadow.Height = Size * 0.07;
        Canvas.SetLeft(Shadow, (Size - Shadow.Width) / 2);
        Canvas.SetTop(Shadow, AnchorY - Shadow.Height / 2);

        _pet = new Pet(
            settings,
            new Animator(animations),
            (x, y) => ScreenService.WorkAreaAt(x, y, _dpiScale),
            () => ScreenService.CursorDip(_dpiScale),
            UserIdle.Seconds);
        _machine = new StateMachine(_pet);

        // 從主螢幕右上方掉下來
        var wa = SystemParameters.WorkArea;
        _pet.X = wa.Right - Size * 1.5;
        _pet.Y = wa.Top + AnchorY;
        _machine.Start(PetState.Fall);
        Render();

        int fps = Math.Clamp(settings.Animation.Fps, 10, 60);
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(1000.0 / fps) };
        _timer.Tick += (_, _) => Tick();

        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) =>
        {
            _clock.Start();
            _lastTick = 0;
            _timer.Start();
        };
    }

    private double Size => _settings.Display.Size;
    private double AnchorY => Size * SpriteAnchorY / SpriteCanvas;

    public bool IsSleeping => _machine.Current == PetState.Sleep;

    // ---------- 給系統匣與右鍵選單用 ----------

    public void ToggleSleep()
    {
        if (_machine.Current == PetState.Sleep)
        {
            _machine.Change(PetState.WakeUp);
        }
        else if (_machine.Current is (PetState.Idle or PetState.Crawl or PetState.Click or PetState.WakeUp) && _pet.OnGround)
        {
            _pet.ForcedSleep = true;
            _machine.Change(PetState.Sleep);
        }
    }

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
            Hide();
        }
    }

    // ---------- 主迴圈 ----------

    private void Tick()
    {
        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastTick, 0, 0.1); // 卡頓時不要一次跳太遠
        _lastTick = now;
        _time += dt;

        _machine.Update(dt);
        _pet.Animator.Update(dt);
        _pet.SquashRemaining = Math.Max(0, _pet.SquashRemaining - dt);
        Render();
    }

    private void Render()
    {
        Sprite.Source = _pet.Animator.Frame;
        var state = _machine.Current;

        // 程式動畫：素材只有單格時也能看出動作
        double sx = 1, sy = 1, angle = 0, offsetY = 0;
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
        }
        if (_pet.SquashRemaining > 0)
        {
            double k = _pet.SquashRemaining / Pet.SquashDuration;
            sy *= 1 - 0.15 * k;
            sx *= 1 + 0.10 * k;
        }

        // sprite 畫的是面向左，面向右就水平翻轉
        SpriteScale.CenterX = Size / 2;
        SpriteScale.CenterY = AnchorY;
        SpriteScale.ScaleX = (_pet.FacingRight ? -1 : 1) * sx;
        SpriteScale.ScaleY = sy;

        // 拖曳時以抓住的位置為軸心晃動
        SpriteRotate.CenterX = Size / 2 - _pet.GrabOffset.X;
        SpriteRotate.CenterY = AnchorY - _pet.GrabOffset.Y;
        SpriteRotate.Angle = angle;
        SpriteTranslate.Y = offsetY;

        bool showShadow = _settings.Display.ShowShadow && state is not (PetState.Drag or PetState.Fall) && _pet.OnGround;
        Shadow.Visibility = showShadow ? Visibility.Visible : Visibility.Hidden;

        Left = _pet.X - Size / 2;
        Top = _pet.Y - AnchorY;
    }

    // ---------- 視窗設定 ----------

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _dpiScale = VisualTreeHelper.GetDpi(this).DpiScaleX;

        // 不出現在 Alt+Tab，點桌寵時也不搶走目前視窗的焦點
        var hwnd = new WindowInteropHelper(this).Handle;
        int ex = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE,
            ex | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);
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
        if ((_pet.Cursor - _pressCursor).Length >= _settings.Behavior.DragThresholdPx)
            _machine.Change(PetState.Drag);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_pressed) return;
        _pressed = false;
        ReleaseMouseCapture();

        switch (_machine.Current)
        {
            case PetState.Drag:
                _machine.ReleaseDrag();
                break;
            case PetState.Sleep:
                _machine.Change(PetState.WakeUp);
                break;
            case PetState.Idle:
            case PetState.Crawl:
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
        if (menu.Items[0] is MenuItem sleepItem)
            sleepItem.Header = IsSleeping ? "叫醒" : "睡覺";
    }

    private void SleepMenu_Click(object sender, RoutedEventArgs e) => ToggleSleep();

    private void ExitMenu_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();
}
