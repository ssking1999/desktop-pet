using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using DesktopPet.Core;
using DesktopPet.Services;

namespace DesktopPet;

/// <summary>
/// 食物工具箱：系統匣「食物工具箱」顯示／隱藏。
/// - 點工具箱：打開（食物從箱子裡冒出來）／關上；按住拖曳可以搬到別的地方
/// - 打開時按住食物拖到桌寵身上放開就是餵食；沒放在桌寵身上，食物會回到箱子
/// - 餵食成功後工具箱自己收起來（隱藏）
///
/// 座標：工具箱位置記錄「箱子底部中心」的實體像素（和桌寵一樣用 SetWindowPos 定位）；視窗內部是 DIP。
/// 素材在 assets/sprites/food/，大小和食物清單在 settings.json 的 foodBox。
/// </summary>
public sealed class FoodBoxWindow : Window
{
    private const double DragThresholdDip = 4;
    private const double EdgePad = 4; // 視窗邊緣留白（DIP）

    private readonly string _foodDir;
    private readonly Func<PetSettings> _settings;
    private readonly Func<(Point FootPx, double SizePx)> _petInfo;
    private readonly Func<FoodItem, Point, bool> _feed;
    private readonly Dictionary<string, BitmapImage?> _images = new(StringComparer.OrdinalIgnoreCase);

    private readonly Canvas _canvas = new();
    private readonly Image _box = new() { Cursor = Cursors.Hand };
    private readonly List<(FoodItem Food, Image Image)> _foods = new();
    private BitmapImage? _closedImage, _openImage;
    private double _closedHeight, _openHeight;

    private IntPtr _hwnd;
    private double _scale = 1;
    private Point? _anchorPx; // 箱子底部中心（實體像素）；null 表示還沒擺過，第一次顯示時放在桌寵旁邊
    private bool _open;

    // 滑鼠：按住箱子（點擊或搬動）
    private bool _boxPressed, _boxMoving;
    private Point _pressCursorPx;
    private Vector _grabOffsetPx; // 箱子底部中心 − 游標

    // 滑鼠：拖著食物
    private (FoodItem Food, Image Image)? _dragging;
    private FoodDragWindow? _dragWindow;

    public FoodBoxWindow(string foodDir, Func<PetSettings> settings,
        Func<(Point FootPx, double SizePx)> petInfo, Func<FoodItem, Point, bool> feed)
    {
        _foodDir = foodDir;
        _settings = settings;
        _petInfo = petInfo;
        _feed = feed;

        Title = "食物工具箱";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Top = -32000; // 定位前先放在畫面外，避免閃一下
        Content = _canvas;
        RenderOptions.SetBitmapScalingMode(_canvas, BitmapScalingMode.HighQuality);

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            _scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            // 不出現在 Alt+Tab、點了也不搶焦點
            int ex = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE,
                ex | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);
        };
        DpiChanged += (_, e) =>
        {
            _scale = e.NewDpi.DpiScaleX;
            Place();
        };
    }

    // ---------- 顯示／隱藏 ----------

    /// <summary>顯示（關著的箱子）。第一次出現在桌寵旁邊的地上，之後記得上次搬去的位置。</summary>
    public void ShowBox()
    {
        BuildLayout();
        SetOpen(false, animate: false);
        if (!IsVisible) Show();
        _scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _anchorPx ??= DefaultAnchor();
        ClampAnchor();
        Place();
    }

    public void HideBox()
    {
        CancelFoodDrag();
        _boxPressed = _boxMoving = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        SetOpen(false, animate: false);
        Hide();
    }

    public void ToggleBox()
    {
        if (IsVisible) HideBox(); else ShowBox();
    }

    private Point DefaultAnchor()
    {
        var (foot, sizePx) = _petInfo();
        var wa = ScreenService.MonitorAt(foot.X, foot.Y - 1).WorkArea;
        double halfWidth = Width / 2 * _scale;
        double x = foot.X - sizePx * 1.6;                                // 預設放在桌寵左邊
        if (x - halfWidth < wa.Left) x = foot.X + sizePx * 1.6;          // 左邊放不下就放右邊
        return new Point(x, wa.Bottom);
    }

    // ---------- 版面（DIP） ----------

    private BitmapImage? LoadImage(string name)
    {
        if (_images.TryGetValue(name, out var cached)) return cached;
        BitmapImage? image = null;
        var path = Path.Combine(_foodDir, name + ".png");
        if (File.Exists(path))
        {
            image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
        }
        _images[name] = image;
        return image;
    }

    /// <summary>依設定排版：箱子在底部中間，食物排成一道小弧線從箱子口冒出來。</summary>
    private void BuildLayout()
    {
        var s = _settings().FoodBox;
        double boxWidth = s.BoxSize, foodSize = s.FoodSize, gap = foodSize * 0.15;

        _closedImage = LoadImage("box_closed");
        _openImage = LoadImage("box_open");
        _closedHeight = HeightFor(_closedImage, boxWidth);
        _openHeight = HeightFor(_openImage, boxWidth);

        _canvas.Children.Clear();
        _foods.Clear();
        foreach (var food in s.Foods)
        {
            var image = LoadImage(food.Image);
            if (image is null) continue; // 找不到圖的食物就不放
            double w = foodSize, h = foodSize;
            if (image.PixelWidth >= image.PixelHeight) h = foodSize * image.PixelHeight / image.PixelWidth;
            else w = foodSize * image.PixelWidth / image.PixelHeight;
            var img = new Image
            {
                Source = image,
                Width = w,
                Height = h,
                Cursor = Cursors.Hand,
                ToolTip = string.IsNullOrWhiteSpace(food.Name) ? null : food.Name,
                RenderTransformOrigin = new Point(0.5, 1), // 從底部長出來
                RenderTransform = new ScaleTransform(0, 0),
                Visibility = Visibility.Hidden,
            };
            _foods.Add((food, img));
        }

        int n = _foods.Count;
        double rowWidth = n * foodSize + Math.Max(0, n - 1) * gap;
        Width = Math.Max(boxWidth, rowWidth) + EdgePad * 2;
        Height = foodSize * 1.3 + _openHeight + EdgePad * 2;

        _box.Width = boxWidth;
        Canvas.SetLeft(_box, (Width - boxWidth) / 2);
        _canvas.Children.Add(_box);

        // 食物：以箱子開口（打開的箱子約一半高度處）為底，中間高、兩邊低
        double boxTop = Height - EdgePad - _openHeight;
        double baseY = boxTop + _openHeight * 0.45;
        for (int i = 0; i < n; i++)
        {
            var img = _foods[i].Image;
            double offset = i - (n - 1) / 2.0;
            double cx = Width / 2 + offset * (foodSize + gap);
            double bottom = baseY - foodSize * 0.25 + Math.Abs(offset) * foodSize * 0.22;
            Canvas.SetLeft(img, cx - img.Width / 2);
            Canvas.SetTop(img, bottom - img.Height);
            _canvas.Children.Add(img);
        }
    }

    private static double HeightFor(BitmapImage? image, double width) =>
        image is null ? width * 0.7 : width * image.PixelHeight / image.PixelWidth;

    private void SetOpen(bool open, bool animate)
    {
        _open = open;
        _box.Source = open ? _openImage : _closedImage;
        _box.Height = open ? _openHeight : _closedHeight;
        Canvas.SetTop(_box, Height - EdgePad - _box.Height);

        for (int i = 0; i < _foods.Count; i++)
        {
            var img = _foods[i].Image;
            var scale = (ScaleTransform)img.RenderTransform;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            img.Visibility = open ? Visibility.Visible : Visibility.Hidden;
            if (!open || !animate)
            {
                scale.ScaleX = scale.ScaleY = open ? 1 : 0;
                continue;
            }
            // 一個接一個彈出來
            var pop = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260))
            {
                BeginTime = TimeSpan.FromMilliseconds(60 * i),
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 },
                FillBehavior = FillBehavior.HoldEnd,
            };
            scale.ScaleX = scale.ScaleY = 0;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        }
    }

    // ---------- 定位（實體像素） ----------

    private void ClampAnchor()
    {
        if (_anchorPx is not { } a) return;
        var wa = ScreenService.MonitorAt(a.X, a.Y - 1).WorkArea;
        double halfWidth = Width / 2 * _scale, height = (Height - EdgePad) * _scale;
        double x = Math.Clamp(a.X, wa.Left + halfWidth, Math.Max(wa.Left + halfWidth, wa.Right - halfWidth));
        double y = Math.Clamp(a.Y, wa.Top + height, Math.Max(wa.Top + height, wa.Bottom));
        _anchorPx = new Point(x, y);
    }

    private void Place()
    {
        if (_hwnd == IntPtr.Zero || _anchorPx is not { } a) return;
        int left = (int)Math.Round(a.X - Width / 2 * _scale);
        int top = (int)Math.Round(a.Y - (Height - EdgePad) * _scale);
        NativeMethods.SetWindowPos(_hwnd, IntPtr.Zero, left, top, 0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
    }

    // ---------- 滑鼠 ----------

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var cursor = ScreenService.CursorPx();

        if (_open && FoodUnder(e.OriginalSource) is { } food)
        {
            StartFoodDrag(food, cursor);
        }
        else if (e.OriginalSource == _box)
        {
            _boxPressed = true;
            _boxMoving = false;
            _pressCursorPx = cursor;
            _grabOffsetPx = (_anchorPx ?? cursor) - cursor;
            CaptureMouse();
        }
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var cursor = ScreenService.CursorPx();
        if (_dragging is not null)
        {
            _dragWindow?.MoveTo(cursor);
        }
        else if (_boxPressed)
        {
            if (!_boxMoving && (cursor - _pressCursorPx).Length >= DragThresholdDip * _scale) _boxMoving = true;
            if (_boxMoving)
            {
                _anchorPx = cursor + _grabOffsetPx;
                ClampAnchor();
                Place();
            }
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        var cursor = ScreenService.CursorPx();

        if (_dragging is { } drag)
        {
            // 先清掉狀態再放開滑鼠，OnLostMouseCapture 才不會當成取消
            _dragging = null;
            CloseDragWindow();
            ReleaseMouseCapture();
            if (_feed(drag.Food, cursor))
            {
                HideBox(); // 餵完就收起來
            }
            else
            {
                drag.Image.Visibility = Visibility.Visible; // 沒餵到，放回箱子
            }
        }
        else if (_boxPressed)
        {
            bool click = !_boxMoving;
            _boxPressed = _boxMoving = false;
            ReleaseMouseCapture();
            if (click) SetOpen(!_open, animate: true);
        }
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        // 被系統搶走滑鼠（例如按了 Win 鍵）：當作取消
        CancelFoodDrag();
        _boxPressed = _boxMoving = false;
    }

    private (FoodItem Food, Image Image)? FoodUnder(object source)
    {
        foreach (var item in _foods)
            if (item.Image == source) return item;
        return null;
    }

    private void StartFoodDrag((FoodItem Food, Image Image) item, Point cursor)
    {
        _dragging = item;
        item.Image.Visibility = Visibility.Hidden;
        _dragWindow = new FoodDragWindow((BitmapSource)item.Image.Source, item.Image.Width * 1.15, item.Image.Height * 1.15);
        _dragWindow.Show();
        _dragWindow.MoveTo(cursor);
        CaptureMouse();
    }

    private void CancelFoodDrag()
    {
        if (_dragging is not { } drag) return;
        _dragging = null;
        CloseDragWindow();
        if (_open) drag.Image.Visibility = Visibility.Visible;
    }

    private void CloseDragWindow()
    {
        _dragWindow?.Close();
        _dragWindow = null;
    }
}

/// <summary>拖著走的食物：跟著游標移動的透明小視窗，完全點穿，不會擋到放開的位置。</summary>
internal sealed class FoodDragWindow : Window
{
    private IntPtr _hwnd;
    private double _scale = 1;

    public FoodDragWindow(BitmapSource image, double width, double height)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Top = -32000;
        IsHitTestVisible = false;
        Width = width;
        Height = height;
        var img = new Image { Source = image, Width = width, Height = height, IsHitTestVisible = false };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        Content = img;

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            _scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            int ex = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE,
                ex | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT);
        };
        DpiChanged += (_, e) => _scale = e.NewDpi.DpiScaleX;
    }

    /// <summary>讓食物中心對準游標（實體像素）。</summary>
    public void MoveTo(Point cursorPx)
    {
        if (_hwnd == IntPtr.Zero) return;
        int left = (int)Math.Round(cursorPx.X - Width / 2 * _scale);
        int top = (int)Math.Round(cursorPx.Y - Height / 2 * _scale);
        NativeMethods.SetWindowPos(_hwnd, IntPtr.Zero, left, top, 0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
    }
}
