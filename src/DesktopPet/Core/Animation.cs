using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace DesktopPet.Core;

public sealed record Animation(string Name, IReadOnlyList<BitmapSource> Frames, double FrameSeconds, bool Loop)
{
    public double Duration => Frames.Count * FrameSeconds;
}

/// <summary>
/// 從 assets/sprites/&lt;狀態&gt;/*.png 載入動畫。缺圖的狀態借用其他狀態的圖，
/// 但保留自己的播放速度和是否循環（例如 click 借 idle 的圖，仍然只播一次）。
/// </summary>
public sealed class AnimationLibrary
{
    // 每格時間（毫秒）與是否循環，對應 docs/美術規格.md
    private static readonly Dictionary<string, (double FrameMs, bool Loop)> Specs = new()
    {
        ["idle"] = (150, true),
        ["crawl"] = (100, true),
        ["drag"] = (100, true),
        ["fall"] = (100, true),
        ["sleep"] = (300, true),
        ["click"] = (100, false),
        ["wakeup"] = (120, false),
    };

    // 缺圖時改用哪個狀態的圖
    private static readonly Dictionary<string, string> Fallbacks = new()
    {
        ["fall"] = "drag",
        ["click"] = "idle",
        ["wakeup"] = "sleep",
        ["crawl"] = "idle",
        ["drag"] = "idle",
        ["sleep"] = "idle",
    };

    private readonly Dictionary<string, Animation> _animations = new();

    public static AnimationLibrary Load(string spritesDir)
    {
        var frames = new Dictionary<string, List<BitmapSource>>();
        foreach (var name in Specs.Keys)
        {
            var dir = Path.Combine(spritesDir, name);
            if (!Directory.Exists(dir)) continue;
            var list = Directory.GetFiles(dir, "*.png")
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .Select(LoadPng)
                .ToList();
            if (list.Count > 0) frames[name] = list;
        }

        if (!frames.ContainsKey("idle"))
            throw new InvalidOperationException($"找不到待機圖，請確認 {Path.Combine(spritesDir, "idle")} 裡有 PNG 檔。");

        var lib = new AnimationLibrary();
        foreach (var (name, spec) in Specs)
        {
            string source = name;
            while (!frames.ContainsKey(source)) source = Fallbacks.TryGetValue(source, out var next) ? next : "idle";
            lib._animations[name] = new Animation(name, frames[source], spec.FrameMs / 1000.0, spec.Loop);
        }
        return lib;
    }

    public Animation Get(string name) =>
        _animations.TryGetValue(name, out var anim) ? anim : _animations["idle"];

    private static BitmapSource LoadPng(string path)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(path);
        image.EndInit();
        image.Freeze();
        return image;
    }
}

/// <summary>播放目前的動畫，計算該顯示哪一格。</summary>
public sealed class Animator
{
    private readonly AnimationLibrary _library;
    private double _time;

    public Animator(AnimationLibrary library)
    {
        _library = library;
        Current = library.Get("idle");
    }

    public Animation Current { get; private set; }

    public int FrameIndex
    {
        get
        {
            int i = (int)(_time / Current.FrameSeconds);
            return Current.Loop ? i % Current.Frames.Count : Math.Min(i, Current.Frames.Count - 1);
        }
    }

    public BitmapSource Frame => Current.Frames[FrameIndex];

    /// <summary>不循環的動畫播完了。</summary>
    public bool Finished => !Current.Loop && _time >= Current.Duration;

    public void Play(string name)
    {
        Current = _library.Get(name);
        _time = 0;
    }

    public void Update(double dt) => _time += dt;
}
