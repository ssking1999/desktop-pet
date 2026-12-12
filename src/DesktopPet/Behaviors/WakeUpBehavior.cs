using System;
using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>從睡覺爬起來，播完回到待機。至少停留 0.5 秒，沒有專屬素材時也看得出醒來的過程。</summary>
public sealed class WakeUpBehavior : BehaviorBase
{
    private const double MinSeconds = 0.5;

    public override string Animation => "wakeup";

    public override void Enter(Pet pet) => pet.SuppressNightSleep();

    public override PetState? Update(Pet pet, double dt, double timeInState)
    {
        if (CheckGround(pet) is { } fall) return fall;
        return timeInState >= Math.Max(MinSeconds, pet.Animator.Current.Duration) ? PetState.Idle : null;
    }
}
