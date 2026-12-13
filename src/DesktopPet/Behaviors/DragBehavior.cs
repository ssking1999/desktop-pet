using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>跟著滑鼠走，並記錄甩動速度，放開時用（放開由 StateMachine.ReleaseDrag 處理）。</summary>
public sealed class DragBehavior : BehaviorBase
{
    public override string Animation => "drag";

    public override void Enter(Pet pet)
    {
        pet.Vx = pet.Vy = 0;
        pet.LeavePerch();
        pet.ForcedSleep = false;
        pet.SuppressNightSleep();
    }

    public override PetState? Update(Pet pet, double dt, double timeInState)
    {
        var cursor = pet.Cursor;
        double x = cursor.X + pet.GrabOffset.X;
        double y = cursor.Y + pet.GrabOffset.Y;
        if (dt > 0)
        {
            // 平滑過的速度，避免最後一幀的抖動決定丟出去的方向
            pet.Vx = pet.Vx * 0.5 + (x - pet.X) / dt * 0.5;
            pet.Vy = pet.Vy * 0.5 + (y - pet.Y) / dt * 0.5;
        }
        pet.X = x;
        pet.Y = y;
        return null;
    }
}
