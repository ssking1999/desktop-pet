using System;
using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>沿著工作區底部爬一段隨機距離，碰到螢幕邊緣就掉頭。</summary>
public sealed class CrawlBehavior : BehaviorBase
{
    private int _direction;
    private double _distance;
    private double _travelled;

    public override string Animation => "crawl";

    public override void Enter(Pet pet)
    {
        _direction = pet.Random.Next(2) == 0 ? -1 : 1;

        // 靠近邊緣時往空曠的那邊爬
        var wa = pet.WorkArea;
        if (pet.X - wa.Left < pet.HalfWidth * 2) _direction = 1;
        else if (wa.Right - pet.X < pet.HalfWidth * 2) _direction = -1;

        pet.FacingRight = _direction > 0;
        _distance = pet.Px(80 + pet.Random.NextDouble() * 320);
        _travelled = 0;
    }

    public override PetState? Update(Pet pet, double dt, double timeInState)
    {
        if (CheckGround(pet) is { } fall) return fall;
        if (pet.Focusing) return PetState.Focus;
        if (pet.ShouldSleep(DateTime.Now)) return PetState.Sleep;
        if (pet.IsHungry) return PetState.Hungry;

        double step = pet.Px(pet.Settings.Behavior.CrawlSpeedPxPerSec) * dt;
        pet.X += _direction * step;
        _travelled += step;

        int hit = pet.ClampX();
        if (hit != 0)
        {
            _direction = -hit;
            pet.FacingRight = _direction > 0;
        }

        bool done = _travelled >= _distance || timeInState >= pet.Settings.Behavior.CrawlMaxSeconds;
        return done ? PetState.Idle : null;
    }
}
