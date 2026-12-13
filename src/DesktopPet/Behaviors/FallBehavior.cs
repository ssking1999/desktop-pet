using System;
using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>
/// 受重力往下掉，有水平速度時會飛出去、撞牆反彈；落地壓扁一下回到待機。
/// 往下掉時腳底穿過作用中視窗的上緣，就落在那個視窗上（站在視窗上）。
/// </summary>
public sealed class FallBehavior : BehaviorBase
{
    /// <summary>放開拖曳時腳底在標題列裡（上緣以下這個距離內）也算落在視窗上（DIP）。</summary>
    private const double LandToleranceDip = 24;

    private IntPtr _ignore;

    public override string Animation => "fall";

    public override void Enter(Pet pet)
    {
        pet.LeavePerch();
        _ignore = pet.FallIgnoreWindow; // 自己跳下來的那個視窗，這次不要又落回去
        pet.FallIgnoreWindow = IntPtr.Zero;
    }

    public override PetState? Update(Pet pet, double dt, double timeInState)
    {
        double prevY = pet.Y;
        pet.Vy = Math.Min(pet.Vy + Gravity(pet) * dt, pet.Px(pet.Settings.Physics.MaxFallSpeedPxPerSec));
        pet.X += pet.Vx * dt;
        pet.Y += pet.Vy * dt;
        pet.Vx *= Math.Max(0, 1 - 1.5 * dt); // 空氣阻力

        int hit = pet.ClampX();
        if (hit != 0) pet.Vx = -pet.Vx * 0.5;
        if (Math.Abs(pet.Vx) > pet.Px(50)) pet.FacingRight = pet.Vx > 0;

        if (pet.Vy >= 0 && TryLandOnWindow(pet, prevY)) return PetState.Idle;

        double ground = pet.Ground;
        if (pet.Vy >= 0 && pet.Y >= ground)
        {
            pet.Y = ground;
            pet.Vx = pet.Vy = 0;
            pet.TriggerSquash();
            return PetState.Idle;
        }
        return null;
    }

    private bool TryLandOnWindow(Pet pet, double prevY)
    {
        if (!pet.Settings.Behavior.PerchOnWindows) return false;
        IntPtr hwnd = pet.Surfaces.ActiveCandidate(pet.SizePx);
        if (hwnd == IntPtr.Zero || hwnd == _ignore || pet.Surfaces.SurfaceOf(hwnd, pet.SizePx) is not { } s) return false;
        if (pet.X < s.Left || pet.X > s.Right) return false;
        if (prevY > s.Top + pet.Px(LandToleranceDip) || pet.Y < s.Top) return false;

        pet.PerchOn(hwnd, s);
        pet.Y = s.Top;
        pet.ClampX();
        pet.Vx = pet.Vy = 0;
        pet.TriggerSquash();
        return true;
    }
}
