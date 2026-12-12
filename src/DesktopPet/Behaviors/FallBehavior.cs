using System;
using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>受重力往下掉，有水平速度時會飛出去、撞牆反彈；落地壓扁一下回到待機。</summary>
public sealed class FallBehavior : BehaviorBase
{
    public override string Animation => "fall";

    public override PetState? Update(Pet pet, double dt, double timeInState)
    {
        var physics = pet.Settings.Physics;
        pet.Vy = Math.Min(pet.Vy + physics.GravityPxPerSec2 * dt, physics.MaxFallSpeedPxPerSec);
        pet.X += pet.Vx * dt;
        pet.Y += pet.Vy * dt;
        pet.Vx *= Math.Max(0, 1 - 1.5 * dt); // 空氣阻力

        int hit = pet.ClampX();
        if (hit != 0) pet.Vx = -pet.Vx * 0.5;
        if (Math.Abs(pet.Vx) > 50) pet.FacingRight = pet.Vx > 0;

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
}
