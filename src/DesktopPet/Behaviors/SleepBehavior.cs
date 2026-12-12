using System;
using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>
/// 趴著睡。白天因為閒置睡著的，使用者一動就醒；深夜睡著或從選單叫它睡的，要點它才醒。
/// </summary>
public sealed class SleepBehavior : BehaviorBase
{
    public override string Animation => "sleep";

    public override void Enter(Pet pet) => pet.Vx = pet.Vy = 0;

    public override PetState? Update(Pet pet, double dt, double timeInState)
    {
        if (CheckGround(pet) is { } fall) return fall;

        bool userActive = pet.UserIdleSeconds < 1;
        if (userActive && !pet.ForcedSleep && !pet.Settings.Behavior.IsNight(DateTime.Now))
            return PetState.WakeUp;
        return null;
    }

    public override void Exit(Pet pet) => pet.ForcedSleep = false;
}
