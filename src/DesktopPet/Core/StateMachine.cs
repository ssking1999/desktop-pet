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
        [PetState.Hungry] = new HungryBehavior(),
        [PetState.Drive] = new DriveBehavior(),
        [PetState.Focus] = new FocusBehavior(),
        [PetState.Vomit] = new VomitBehavior(),
        [PetState.Yummy] = new YummyBehavior(),
        [PetState.Jump] = new JumpBehavior(),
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

    /// <summary>狀態切換後觸發（舊狀態、新狀態），給音效等外部反應用。</summary>
    public event Action<PetState, PetState>? StateChanged;

    public void Change(PetState next)
    {
        if (!_started) { Start(next); return; }
        var previous = Current;
        _behaviors[Current].Exit(_pet);
        Current = next;
        Enter(next);
        StateChanged?.Invoke(previous, next);
    }

    public void Update(double dt)
    {
        TimeInState += dt;
        _pet.FollowPerch(); // 站在視窗上：視窗移動就跟著走，視窗不見了就離開（接著會掉下去）

        // 醒著的時間累積到設定的間隔就會餓（睡覺不算）
        if (Current != PetState.Sleep && !_pet.IsHungry)
        {
            _pet.AwakeSecondsSinceFed += dt;
            if (_pet.AwakeSecondsSinceFed >= _pet.Settings.Behavior.HungerIntervalMinutes * 60)
                _pet.IsHungry = true;
        }

        if (_behaviors[Current].Update(_pet, dt, TimeInState) is { } next && next != Current)
            Change(next);
    }

    /// <summary>餵食：吃飽了開心跳一下；睡著時會先醒來；在空中或被抓著時只算吃飽，不打斷動作。</summary>
    public void Feed()
    {
        _pet.Feed();
        switch (Current)
        {
            case PetState.Sleep:
                Change(PetState.WakeUp);
                break;
            case PetState.Idle:
            case PetState.Crawl:
            case PetState.Hungry:
            case PetState.Focus:
                if (_pet.OnGround) Change(PetState.Click);
                break;
        }
    }

    /// <summary>
    /// 從食物工具箱餵食：依食物進入嘔吐或愉悅狀態（睡著、開車、專心工作中都會直接反應）。
    /// 在空中或被抓著時不能吃，回傳 false。
    /// </summary>
    public bool Eat(PetState reaction, bool fillsHunger)
    {
        if (Current is PetState.Drag or PetState.Fall || !_pet.OnGround) return false;
        if (fillsHunger) _pet.Feed();
        _pet.ForcedSleep = false;
        _pet.SuppressNightSleep();
        Change(reaction);
        return true;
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
