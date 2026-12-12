using System;
using System.Collections.Generic;
using DesktopPet.Behaviors;

namespace DesktopPet.Core;

/// <summary>只負責切換狀態；移動與物理寫在各個 Behavior。轉換規則見 docs/狀態機.md。</summary>
public sealed class StateMachine
{
    private const double MaxThrowSpeed = 1500; // DIP/秒

    private readonly Pet _pet;
    private readonly Dictionary<PetState, IBehavior> _behaviors = new()
    {
        [PetState.Idle] = new IdleBehavior(),
        [PetState.Crawl] = new CrawlBehavior(),
        [PetState.Drag] = new DragBehavior(),
        [PetState.Fall] = new FallBehavior(),
        [PetState.Sleep] = new SleepBehavior(),
        [PetState.Click] = new ClickBehavior(),
        [PetState.WakeUp] = new WakeUpBehavior(),
    };
    private bool _started;

    public StateMachine(Pet pet) => _pet = pet;

    public PetState Current { get; private set; }
    public double TimeInState { get; private set; }

    public void Start(PetState state)
    {
        Current = state;
        Enter(state);
        _started = true;
    }

    public void Change(PetState next)
    {
        if (!_started) { Start(next); return; }
        _behaviors[Current].Exit(_pet);
        Current = next;
        Enter(next);
    }

    public void Update(double dt)
    {
        TimeInState += dt;
        if (_behaviors[Current].Update(_pet, dt, TimeInState) is { } next && next != Current)
            Change(next);
    }

    /// <summary>放開拖曳：在空中就掉下來（保留甩動速度），已經在地上就回到待機。</summary>
    public void ReleaseDrag()
    {
        if (Current != PetState.Drag) return;
        double ground = _pet.Ground;
        if (_pet.Y < ground - 1)
        {
            double max = _pet.Px(MaxThrowSpeed);
            _pet.Vx = Math.Clamp(_pet.Vx, -max, max);
            _pet.Vy = Math.Clamp(_pet.Vy, -max, max);
            Change(PetState.Fall);
        }
        else
        {
            _pet.Y = ground; // 拖到工作列上也會被放回地面
            Change(PetState.Idle);
        }
    }

    private void Enter(PetState state)
    {
        TimeInState = 0;
        var behavior = _behaviors[state];
        _pet.Animator.Play(behavior.Animation);
        behavior.Enter(_pet);
    }
}
