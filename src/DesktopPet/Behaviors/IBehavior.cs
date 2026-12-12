using DesktopPet.Core;

namespace DesktopPet.Behaviors;

public interface IBehavior
{
    /// <summary>對應 assets/sprites/ 底下的資料夾名稱。</summary>
    string Animation { get; }

    void Enter(Pet pet);

    /// <summary>每幀呼叫。回傳下一個狀態，null 表示維持目前狀態。</summary>
    PetState? Update(Pet pet, double dt, double timeInState);

    void Exit(Pet pet);
}

public abstract class BehaviorBase : IBehavior
{
    public abstract string Animation { get; }
    public virtual void Enter(Pet pet) { }
    public abstract PetState? Update(Pet pet, double dt, double timeInState);
    public virtual void Exit(Pet pet) { }

    /// <summary>
    /// 站在地上的狀態都要檢查：腳底離地（例如工作列被收起、換了螢幕解析度）就掉下去，
    /// 陷進地面就拉回來。
    /// </summary>
    protected static PetState? CheckGround(Pet pet)
    {
        double ground = pet.Ground;
        if (pet.Y < ground - 1)
        {
            pet.Vx = pet.Vy = 0;
            return PetState.Fall;
        }
        if (pet.Y > ground) pet.Y = ground;
        pet.ClampX();
        return null;
    }

    /// <summary>重力（實體像素／秒²）。</summary>
    protected static double Gravity(Pet pet) => pet.Px(pet.Settings.Physics.GravityPxPerSec2);
}
