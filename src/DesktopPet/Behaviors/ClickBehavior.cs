using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>被戳一下：原地跳一下，落地後播完反應動畫回到待機。</summary>
public sealed class ClickBehavior : BehaviorBase
{
    private const double HopSpeed = 320;
    private bool _landed;

    public override string Animation => "click";

    public override void Enter(Pet pet)
    {
        pet.SuppressNightSleep();
        pet.Vx = 0;
        pet.Vy = -HopSpeed;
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
        return _landed && pet.Animator.Finished ? PetState.Idle : null;
    }
}
