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

        // 車子比角色寬，用自己的半寬判斷邊緣
        var wa = pet.WorkArea;
        double half = pet.Px(pet.Settings.Display.Size * HalfWidthRatio);
        if (pet.X < wa.Left + half) { pet.X = wa.Left + half; _direction = 1; }
        else if (pet.X > wa.Right - half) { pet.X = wa.Right - half; _direction = -1; }
        pet.FacingRight = _direction > 0;
        return null;
    }

    public static bool IsSpeaking(double timeInState) => timeInState % SpeechCycleSeconds < SpeechShowSeconds;
}
