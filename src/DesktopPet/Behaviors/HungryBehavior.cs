using System;
using DesktopPet.Core;

namespace DesktopPet.Behaviors;

/// <summary>
/// 肚子餓：坐著摸肚子、表情痛苦，對話泡泡喊餓（泡泡由 MainWindow 顯示）。
/// 一直餓到被餵食為止；使用者太久沒操作還是會睡著，醒來後繼續餓。
/// </summary>
public sealed class HungryBehavior : BehaviorBase
{
    /// <summary>對話泡泡：每隔這麼久喊一次。</summary>
    public const double SpeechCycleSeconds = 30;

    /// <summary>對話泡泡：每次顯示幾秒。</summary>
    public const double SpeechShowSeconds = 6;

    public override string Animation => "hungry";

    public override void Enter(Pet pet) => pet.Vx = pet.Vy = 0;

    public override PetState? Update(Pet pet, double dt, double timeInState)
    {
        if (CheckGround(pet) is { } fall) return fall;
        if (!pet.IsHungry) return PetState.Idle;
        if (pet.Focusing) return PetState.Focus; // 番茄鐘工作中先忍著，休息時再喊
        if (pet.ShouldSleep(DateTime.Now)) return PetState.Sleep;
        return null;
    }

    public static bool IsSpeaking(double timeInState) => timeInState % SpeechCycleSeconds < SpeechShowSeconds;
}
