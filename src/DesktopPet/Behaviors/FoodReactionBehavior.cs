using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>
/// 吃了食物工具箱的東西之後的反應：原地維持 foodBox.reactionSeconds 秒，然後回到待機。
/// 台詞（對話泡泡）由 MainWindow 在餵食時顯示，抖動等程式動畫在 MainWindow.Render。
/// </summary>
public abstract class FoodReactionBehavior : BehaviorBase
{
    public override void Enter(Pet pet) => pet.Vx = pet.Vy = 0;

    public override PetState? Update(Pet pet, double dt, double timeInState)
    {
        if (CheckGround(pet) is { } fall) return fall;
        return timeInState >= pet.Settings.FoodBox.ReactionSeconds ? PetState.Idle : null;
    }
}

/// <summary>嘔吐：吃到討厭的東西（烤雞、香菜），摀嘴作嘔。</summary>
public sealed class VomitBehavior : FoodReactionBehavior
{
    public override string Animation => "vomit";
}

/// <summary>太美味了：吃到喜歡的東西（拉麵、相演），開心地吃。</summary>
public sealed class YummyBehavior : FoodReactionBehavior
{
    public override string Animation => "yummy";
}
