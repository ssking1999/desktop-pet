using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>
/// 開車（睡著開）：坐在車上沿著工作區底部慢慢開，碰到螢幕邊緣掉頭；對話泡泡由 MainWindow 顯示。
/// 只能從選單進入，要從選單「停車」或點它一下才會停（→ WakeUp）。不會自己睡著或喊餓。
/// </summary>
public sealed class DriveBehavior : BehaviorBase
{
    /// <summary>車子圖片顯示時放大的倍數（drive 圖是連車子一起塞進 256 畫布，放大才不會太小）。</summary>
    public const double DisplayScale = 1.4;

    /// <summary>車子半寬佔角色大小的比例（放大後），用來判斷碰到螢幕邊緣。</summary>
    private const double HalfWidthRatio = 0.66;

    /// <summary>對話泡泡：每隔這麼久說一次、每次幾秒（一進入就先說）。</summary>
    public const double SpeechCycleSeconds = 20, SpeechShowSeconds = 6;

    private int _direction;

    public override string Animation => "drive";

    public override void Enter(Pet pet)
    {
        pet.Vx = pet.Vy = 0;
        _direction = pet.FacingRight ? 1 : -1;
    }

    public override PetState? Update(Pet pet, double dt, double timeInState)
    {
        if (CheckGround(pet) is { } fall) return fall;

        pet.X += _direction * pet.Px(pet.Settings.Behavior.DriveSpeedPxPerSec) * dt;

        // 車子比角色寬，用自己的半寬判斷邊緣（站在視窗上時是視窗寬度；比車子窄就停在中間）
        double half = pet.Px(pet.Settings.Display.Size * HalfWidthRatio);
        double min = pet.SurfaceLeft + half, max = pet.SurfaceRight - half;
        if (min > max) pet.X = (pet.SurfaceLeft + pet.SurfaceRight) / 2;
        else if (pet.X < min) { pet.X = min; _direction = 1; }
        else if (pet.X > max) { pet.X = max; _direction = -1; }
        pet.FacingRight = _direction > 0;
        return null;
    }

    public static bool IsSpeaking(double timeInState) => timeInState % SpeechCycleSeconds < SpeechShowSeconds;
}
