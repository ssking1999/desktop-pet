using System;

namespace DesktopPet.Core;

public enum PomodoroPhase
{
    Off,
    Work,
    Break,
}

/// <summary>
/// 番茄鐘計時：工作 → 休息 → 工作…，每完成 longBreakEvery 個番茄換一次長休息。
/// 只負責計時與「切換的那一刻」，桌寵怎麼反應由 MainWindow 決定。
/// 用實際時間（DateTime）計算，電腦睡眠或程式卡頓也不會讓計時變慢。
/// </summary>
public sealed class PomodoroService
{
    private DateTime _phaseEnd;

    public PomodoroPhase Phase { get; private set; } = PomodoroPhase.Off;

    /// <summary>這一輪已完成幾個番茄（工作時段）。</summary>
    public int Completed { get; private set; }

    /// <summary>目前是不是長休息。</summary>
    public bool IsLongBreak { get; private set; }

    public TimeSpan Remaining(DateTime now) =>
        Phase == PomodoroPhase.Off ? TimeSpan.Zero : _phaseEnd > now ? _phaseEnd - now : TimeSpan.Zero;

    public void Start(PomodoroSettings s, DateTime now)
    {
        Completed = 0;
        StartWork(s, now);
    }

    public void Stop()
    {
        Phase = PomodoroPhase.Off;
        IsLongBreak = false;
    }

    /// <summary>每幀呼叫。這一幀切換了階段就回傳新的階段，否則回傳 null。</summary>
    public PomodoroPhase? Update(PomodoroSettings s, DateTime now)
    {
        if (Phase == PomodoroPhase.Off || now < _phaseEnd) return null;

        if (Phase == PomodoroPhase.Work)
        {
            Completed++;
            IsLongBreak = s.LongBreakEvery > 0 && Completed % s.LongBreakEvery == 0;
            Phase = PomodoroPhase.Break;
            _phaseEnd = now.AddMinutes(IsLongBreak ? s.LongBreakMinutes : s.BreakMinutes);
        }
        else
        {
            StartWork(s, now);
        }
        return Phase;
    }

    private void StartWork(PomodoroSettings s, DateTime now)
    {
        Phase = PomodoroPhase.Work;
        IsLongBreak = false;
        _phaseEnd = now.AddMinutes(s.WorkMinutes);
    }
}
