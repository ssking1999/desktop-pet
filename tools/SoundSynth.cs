// 用數學合成暫用音效（16-bit 單聲道 WAV）。之後有真人錄音時，直接用同檔名的 .wav 取代即可。
using System;
using System.IO;

public static class SoundSynth
{
    const int Rate = 44100;
    static readonly Random Rng = new Random(12345); // 固定種子，每次產生的檔案都一樣

    // ---------- 共用 ----------
    static double[] Buffer(double seconds) { return new double[(int)(seconds * Rate)]; }

    static double Saw(double phase) { return 2 * (phase - Math.Floor(phase + 0.5)); }

    /// <summary>淡入淡出，避免頭尾「啪」一聲。</summary>
    static void Fade(double[] s, double inSec, double outSec)
    {
        int a = (int)(inSec * Rate), b = (int)(outSec * Rate);
        for (int i = 0; i < a && i < s.Length; i++) s[i] *= (double)i / a;
        for (int i = 0; i < b && i < s.Length; i++) s[s.Length - 1 - i] *= (double)i / b;
    }

    /// <summary>簡單的一階低通，讓聲音不要太刺。</summary>
    static void LowPass(double[] s, double cutoff)
    {
        double rc = 1 / (2 * Math.PI * cutoff), dt = 1.0 / Rate, k = dt / (rc + dt), y = 0;
        for (int i = 0; i < s.Length; i++) { y += k * (s[i] - y); s[i] = y; }
    }

    /// <summary>
    /// 豬叫般的一個音節：鋸齒波加上鼻音共振（用兩個帶通近似），音高從 f0 滑到 f1，帶一點顫音。
    /// </summary>
    static void Syllable(double[] s, double start, double len, double f0, double f1, double vibrato, double amp)
    {
        int i0 = (int)(start * Rate), n = (int)(len * Rate);
        double phase = 0;
        double bp1a = 0, bp1b = 0, bp2a = 0, bp2b = 0;
        for (int j = 0; j < n && i0 + j < s.Length; j++)
        {
            double t = (double)j / n;
            double f = f0 + (f1 - f0) * t * t;
            f *= 1 + vibrato * Math.Sin(2 * Math.PI * 7 * j / Rate);
            phase += f / Rate;
            double raw = Saw(phase) + 0.3 * (Rng.NextDouble() * 2 - 1) * 0.2;
            // 兩個共振峰（狀態變數濾波器）
            bp1a += 0.25 * (raw - bp1a - 0.6 * bp1b); bp1b += 0.25 * bp1a;
            bp2a += 0.55 * (raw - bp2a - 0.4 * bp2b); bp2b += 0.55 * bp2a;
            double env = Math.Min(1, t / 0.08) * Math.Pow(1 - t, 0.6);
            s[i0 + j] += amp * env * (0.6 * bp1a + 0.4 * bp2a);
        }
    }

    // ---------- 各個音效 ----------

    /// <summary>被抓起來：「Go～Gi～」兩個音節，第二個往上揚。</summary>
    public static double[] Gogi()
    {
        var s = Buffer(0.75);
        Syllable(s, 0.00, 0.26, 260, 220, 0.02, 1.0);
        Syllable(s, 0.28, 0.45, 420, 760, 0.04, 1.0);
        LowPass(s, 4000);
        Fade(s, 0.005, 0.05);
        return s;
    }

    /// <summary>被戳：短促的「啵」。</summary>
    public static double[] Pop()
    {
        var s = Buffer(0.14);
        double phase = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / s.Length;
            phase += (500 + 900 * t) / Rate;
            s[i] = Math.Sin(2 * Math.PI * phase) * Math.Exp(-t * 6);
        }
        Fade(s, 0.002, 0.02);
        return s;
    }

    /// <summary>提醒：「叮～」鈴聲（兩個音，帶泛音、指數衰減）。</summary>
    public static double[] Ding()
    {
        var s = Buffer(1.2);
        double[] notes = { 1046.5, 1318.5 };  // C6、E6
        for (int n = 0; n < notes.Length; n++)
        {
            int i0 = (int)(n * 0.15 * Rate);
            for (int i = i0; i < s.Length; i++)
            {
                double t = (double)(i - i0) / Rate;
                double env = Math.Exp(-t * 4);
                double f = notes[n];
                s[i] += 0.5 * env * (Math.Sin(2 * Math.PI * f * t) + 0.3 * Math.Sin(2 * Math.PI * f * 2.76 * t) * Math.Exp(-t * 6));
            }
        }
        Fade(s, 0.002, 0.1);
        return s;
    }

    /// <summary>
    /// 打呼：吸氣時鼻腔震動（低頻嗡嗡 + 雜訊），吐氣時小小的呼氣聲，一個循環 3.5 秒（和睡覺時的呼吸動畫同步），可以循環播放。
    /// </summary>
    public static double[] Snore()
    {
        var s = Buffer(3.5);
        double phase = 0, noiseLp = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate;
            double v = 0;
            noiseLp += 0.08 * ((Rng.NextDouble() * 2 - 1) - noiseLp);
            if (t < 1.5)
            {
                // 吸氣：打呼主體
                double env = Math.Sin(Math.PI * t / 1.5);
                env *= env;
                phase += (38 + 6 * Math.Sin(Math.PI * t / 1.5)) / Rate;
                double buzz = Saw(phase) * (0.6 + 0.4 * Math.Sin(2 * Math.PI * phase * 3));
                v = env * (0.7 * buzz + 1.2 * noiseLp);
            }
            else if (t > 1.9 && t < 3.0)
            {
                // 吐氣：輕輕的「呼～」
                double k = (t - 1.9) / 1.1;
                v = 0.5 * Math.Sin(Math.PI * k) * noiseLp;
            }
            s[i] = v;
        }
        LowPass(s, 900);
        Fade(s, 0.01, 0.01);
        return s;
    }

    /// <summary>肚子餓：「咕嚕咕嚕」，低頻、忽高忽低。</summary>
    public static double[] Growl()
    {
        var s = Buffer(1.3);
        double phase = 0, noiseLp = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / s.Length;
            double f = 90 + 50 * Math.Sin(2 * Math.PI * 3.3 * t) + 30 * Math.Sin(2 * Math.PI * 7.1 * t);
            phase += f / Rate;
            noiseLp += 0.05 * ((Rng.NextDouble() * 2 - 1) - noiseLp);
            // 一陣一陣的「咕嚕」
            double gurgle = Math.Pow(Math.Abs(Math.Sin(2 * Math.PI * 4.5 * t * (1 + 0.3 * t))), 3);
            double env = Math.Sin(Math.PI * t);
            s[i] = env * gurgle * (Saw(phase) * 0.7 + noiseLp * 3);
        }
        LowPass(s, 500);
        Fade(s, 0.01, 0.05);
        return s;
    }

    // ---------- 輸出 ----------

    /// <summary>正規化到指定峰值後寫成 WAV。</summary>
    public static void Save(double[] s, string path, double peak)
    {
        double max = 1e-9;
        foreach (var v in s) max = Math.Max(max, Math.Abs(v));
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int bytes = s.Length * 2;
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes);
            w.Write(new[] { 'W', 'A', 'V', 'E' });
            w.Write(new[] { 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
            foreach (var v in s) w.Write((short)Math.Round(v / max * peak * 32767));
        }
    }
}
