using System;
using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>被戳一下：嚇一跳原地跳起來（頭上冒「!!」），落地後回到待機。</summary>
public sealed class ClickBehavior : BehaviorBase
{
    private const double HopSpeed = 320;     // DIP/秒
    private const double MinSeconds = 0.7;   // 讓「!!」特效停留夠久看得到
    private bool _landed;

    public override string Animation => "click";

    public override void Enter(Pet pet)
    {
        pet.SuppressNightSleep();
        pet.Vx = 0;
        pet.Vy = -pet.Px(HopSpeed);
        _landed = false;
    }

    public override PetState? Update(Pet pet, double dt, double timeInState)
    {
        if (!_landed)
        {
            pet.Vy += Gravity(pet) * dt;
            pet.Y += pet.Vy * dt;
            double ground = pet.Ground;
            if (pet.Vy > 0 && pet.Y >= ground)
            {
                pet.Y = ground;
                pet.Vy = 0;
                _landed = true;
                pet.TriggerSquash();
            }
        }
        bool done = _landed && pet.Animator.Finished && timeInState >= Math.Max(MinSeconds, pet.Animator.Current.Duration);
        return done ? PetState.Idle : null;
    }
}
