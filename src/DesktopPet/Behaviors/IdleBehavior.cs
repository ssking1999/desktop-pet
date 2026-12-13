using System;
using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>坐著發呆，時間到就去爬；使用者太久沒操作或深夜就睡覺。</summary>
public sealed class IdleBehavior : BehaviorBase
{
    private double _duration;

    public override string Animation => "idle";

    public override void Enter(Pet pet)
    {
        pet.Vx = pet.Vy = 0;
        var b = pet.Settings.Behavior;
        _duration = b.IdleMinSeconds + pet.Random.NextDouble() * Math.Max(0, b.IdleMaxSeconds - b.IdleMinSeconds);
    }

    public override PetState? Update(Pet pet, double dt, double timeInState)
    {
        if (CheckGround(pet) is { } fall) return fall;
        if (pet.Focusing) return PetState.Focus;
        if (pet.ShouldSleep(DateTime.Now)) return PetState.Sleep;
        if (pet.IsHungry) return PetState.Hungry;
        return timeInState >= _duration ? PetState.Crawl : null;
    }
}
