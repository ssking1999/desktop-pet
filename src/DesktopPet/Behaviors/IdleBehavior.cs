using System;
using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>
/// 坐著發呆，時間到就去爬、跳到作用中視窗上，或從視窗上跳下去；使用者太久沒操作或深夜就睡覺。
/// </summary>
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
        return timeInState >= _duration ? Next(pet) : null;
    }

    private static PetState Next(Pet pet)
    {
        var b = pet.Settings.Behavior;
        if (!b.PerchOnWindows) return PetState.Crawl;

        // 作用中的視窗可以站、而且不是現在站的這個：跳上去
        IntPtr active = pet.Surfaces.ActiveCandidate(pet.SizePx);
        if (active != IntPtr.Zero && active != pet.PerchWindow && pet.Random.NextDouble() < b.PerchChance)
        {
            pet.JumpTarget = active;
            return PetState.Jump;
        }

        // 站在視窗上：偶爾自己往旁邊跳下去，回到地面
        if (pet.IsPerched && pet.Random.NextDouble() < b.PerchLeaveChance)
        {
            pet.FallIgnoreWindow = pet.PerchWindow;
            pet.LeavePerch();
            int direction = pet.FacingRight ? 1 : -1;
            pet.Vx = direction * pet.Px(160);
            pet.Vy = -pet.Px(320);
            return PetState.Fall;
        }
        return PetState.Crawl;
    }
}
