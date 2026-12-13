using System;
using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>
/// 跳到作用中視窗的標題列上（目標在 pet.JumpTarget）。走一條拋物線，落在視窗上緣離起跳點最近的位置；
/// 跳的途中視窗移動了，落點也跟著改。視窗不能站了（關掉、縮小…）就直接掉下來。
/// </summary>
public sealed class JumpBehavior : BehaviorBase
{
    private const double ArcDip = 70;         // 拋物線額外往上的高度（DIP）
    private const double SpeedDipPerSec = 1200; // 換算跳躍時間用

    private double _x0, _y0, _duration;

    public override string Animation => "jump";

    public override void Enter(Pet pet)
    {
        pet.LeavePerch(); // 從另一個視窗跳過來時，先離開原本的視窗
        pet.Vx = pet.Vy = 0;
        _x0 = pet.X;
        _y0 = pet.Y;
        _duration = 0.6;
        if (Target(pet) is { } t)
        {
            double distance = Math.Sqrt((t.X - _x0) * (t.X - _x0) + (t.Y - _y0) * (t.Y - _y0));
            _duration = Math.Clamp(0.45 + distance / pet.Px(SpeedDipPerSec), 0.5, 1.2);
            if (Math.Abs(t.X - _x0) > 1) pet.FacingRight = t.X > _x0;
        }
    }

    public override PetState? Update(Pet pet, double dt, double timeInState)
    {
        if (Target(pet) is not { } t)
        {
            pet.JumpTarget = IntPtr.Zero;
            return PetState.Fall; // 目標視窗不見了，保留目前的速度掉下去
        }

        double p = Math.Min(1, timeInState / _duration);
        double arc = pet.Px(ArcDip) + Math.Abs(_y0 - t.Y) * 0.15;
        double x = _x0 + (t.X - _x0) * p;
        double y = _y0 + (t.Y - _y0) * p - arc * 4 * p * (1 - p);
        if (dt > 0)
        {
            pet.Vx = (x - pet.X) / dt;
            pet.Vy = (y - pet.Y) / dt;
        }
        pet.X = x;
        pet.Y = y;

        if (p < 1) return null;
        pet.PerchOn(pet.JumpTarget, t.Surface);
        pet.JumpTarget = IntPtr.Zero;
        pet.Vx = pet.Vy = 0;
        pet.TriggerSquash();
        return PetState.Idle;
    }

    /// <summary>落點：目標視窗上緣，左右取離起跳點最近、站得下的位置。</summary>
    private (double X, double Y, WindowSurface Surface)? Target(Pet pet)
    {
        if (pet.JumpTarget == IntPtr.Zero || pet.Surfaces.SurfaceOf(pet.JumpTarget, pet.SizePx) is not { } s) return null;
        double half = pet.HalfWidth;
        double x = Math.Clamp(_x0, s.Left + half, Math.Max(s.Left + half, s.Right - half));
        return (x, s.Top, s);
    }
}
