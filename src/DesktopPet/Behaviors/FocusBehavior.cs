using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>
/// 專心工作：番茄鐘工作時段坐著打筆電陪你，不爬、不睡、不喊餓（餓了等休息時再喊）。
/// 工作時段結束（pet.Focusing 變 false）就回到待機；休息提醒由 MainWindow 處理。
/// </summary>
public sealed class FocusBehavior : BehaviorBase
{
    public override string Animation => "focus";

    public override void Enter(Pet pet) => pet.Vx = pet.Vy = 0;

    public override PetState? Update(Pet pet, double dt, double timeInState)
    {
        if (CheckGround(pet) is { } fall) return fall;
        return pet.Focusing ? null : PetState.Idle;
    }
}
