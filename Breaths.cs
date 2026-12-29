using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MXUtau;

// Porte de Breaths.java + colocação das respirações do Renderer.java.
public static partial class Synth
{
    public static bool Breathe = true, BreathUseBank = true, BreathAtStart;
    public static int BreathLevel = 50, BreathMinGap = 450, BreathMaxLen = 380, BreathBright = 50;

    static readonly string[] BreathLyrics = { "br", "breath", "breathe", "brth", "inhale", "息", "息継ぎ", "いき", "いきつぎ", "ブレス", "ぶれす" };

    static bool IsBreath(string lyric)
    {
        var l = (lyric ?? "").Trim().ToLowerInvariant();
        return BreathLyrics.Contains(l) || System.Text.RegularExpressions.Regex.IsMatch(l, "^br[0-9]{1,2}$");
    }

    // "br" sem alias no banco = respiração colocada à mão.
    static bool IsManualBreath(Note n) => IsBreath(n.Lyric) && Find(n.Lyric, "-") == null;

    static void AddBreaths(float[] mix, List<Note> notes, double spt)
    {
        double toMs = spt * 1000 / Rate, level = BreathLevel / 50.0;
        var bank = !BreathUseBank ? null : BreathLyrics.Select(a => Bank.GetValueOrDefault(a))
            .Concat(Bank.Where(p => IsBreath(p.Key)).Select(p => p.Value))
            .FirstOrDefault(o => o != null && File.Exists(o.File));
        float[] wav = bank == null ? null : ReadWav(bank.File);

        var manual = notes.Where(IsManualBreath).ToList();
        foreach (var n in manual)
            PlaceBreath(mix, bank, wav, n.Start * toMs, n.Length * toMs, level * Math.Max(0, n.Volume) / 100.0, false);
        if (!Breathe) return;

        double prevEnd = BreathAtStart ? 0 : double.NaN;
        foreach (var n in notes)
        {
            var l = (n.Lyric ?? "").Trim();
            if (l == "" || l == "-" || l.Equals("R", StringComparison.OrdinalIgnoreCase) || manual.Contains(n)) continue;
            double pre = double.IsNaN(n.Preutter) ? Find(l, "-", n.Tone)?.Pre ?? 0 : n.Preutter;
            double singStart = n.Start * toMs - Math.Max(0, pre) * Math.Pow(2, 1 - n.Velocity / 100.0);
            if (!double.IsNaN(prevEnd))
            {
                double gap = singStart - prevEnd;
                bool hasManual = manual.Any(m => m.Start * toMs >= prevEnd - 50 && m.Start * toMs <= singStart);
                if (gap >= BreathMinGap && !hasManual)
                {
                    double boundary = singStart - 35;
                    double dur = Math.Max(140, Math.Min(BreathMaxLen, gap * 0.55)), start = boundary - dur;
                    if (start < prevEnd + 80) { start = prevEnd + 80; dur = boundary - start; }
                    if (dur >= 110) PlaceBreath(mix, bank, wav, start, dur, level, true);
                }
            }
            double e = (n.Start + n.Length) * toMs;
            prevEnd = double.IsNaN(prevEnd) ? e : Math.Max(prevEnd, e);
        }
    }

    static void PlaceBreath(float[] mix, Oto bank, float[] wav, double startMs, double durMs, double gain, bool auto)
    {
        int st = (int)Math.Round(startMs * Rate / 1000), n = (int)Math.Round(durMs * Rate / 1000);
        if (n < 64 || gain <= 0) return;
        if (wav != null && wav.Length > 0)
        {
            int a = (int)Math.Clamp(bank.Offset * Rate / 1000, 0, wav.Length - 1);
            int end = bank.Cutoff < 0 ? a + (int)(-bank.Cutoff * Rate / 1000) : wav.Length - (int)(bank.Cutoff * Rate / 1000);
            end = Math.Min(wav.Length, end);
            if (end <= a + 441) end = wav.Length;
            int len = Math.Min(n, end - a);
            if (len > 441)
            {
                var sample = wav.Skip(a).Take(len).ToArray();
                float peak = Math.Max(1e-6f, sample.Max(v => Math.Abs(v)));
                if (auto && len < n) st += n - len;
                MixBreath(mix, sample, st, (float)(0.28 * gain / peak), Rate * 15 / 1000, Rate * 25 / 1000);
                return;
            }
        }
        long seed = (Humanizer.Track + 1) * 1000003L + (long)startMs + Humanizer.Seed * 31L;
        MixBreath(mix, SynthBreath(n, BreathBright / 100.0, seed), st, (float)(0.26 * gain), Rate * 3 / 1000, Rate * 6 / 1000);
    }

    // Ruído em duas faixas (corpo e brilho) com envelope de inalação; pico = 1.
    static float[] SynthBreath(int n, double bright, long seed)
    {
        var y = new float[n];
        var rnd = new Random(unchecked((int)seed));
        var bp1 = new Biquad(0, 1400 + 1400 * bright, 0.6);
        var bp2 = new Biquad(0, 3000 + 2200 * bright, 0.8);
        var hp = new Biquad(1, 400, 0.7);
        var lp1 = new Biquad(-1, 5200 + 3000 * bright, 0.7);
        var lp2 = new Biquad(-1, 5200 + 3000 * bright, 0.7);
        double peak = 1e-9;
        for (int i = 0; i < n; i++)
        {
            double w = Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
            double v = lp2.Run(lp1.Run(hp.Run(0.9 * bp1.Run(w) + 0.45 * bp2.Run(w) + 0.05 * w)));
            double u = i / (double)n;
            double env = Smooth(u / 0.38) * (1 - Smooth((u - 0.78) / 0.22)) * (0.8 + 0.2 * Math.Min(1, u / 0.7));
            v *= env * (1 + 0.2 * Humanizer.Noise(seed, i / (Rate * 0.07)));
            y[i] = (float)v;
            peak = Math.Max(peak, Math.Abs(v));
        }
        for (int i = 0; i < n; i++) y[i] /= (float)peak;
        return y;
    }

    static double Smooth(double u) { u = Math.Clamp(u, 0, 1); return u * u * (3 - 2 * u); }

    static void MixBreath(float[] mix, float[] snd, int start, float gain, int fadeIn, int fadeOut)
    {
        int n = snd.Length;
        fadeIn = Math.Min(fadeIn, n / 2);
        fadeOut = Math.Min(fadeOut, n / 2);
        for (int i = 0; i < n; i++)
        {
            if (start + i < 0 || start + i >= mix.Length) continue;
            float e = gain;
            if (i < fadeIn) e *= i / (float)fadeIn;
            if (n - 1 - i < fadeOut) e *= (n - 1 - i) / (float)fadeOut;
            mix[start + i] += snd[i] * e;
        }
    }

    // type: -1 passa-baixa, 0 passa-banda, 1 passa-alta
    class Biquad
    {
        readonly double b0, b1, b2, a1, a2;
        double x1, x2, y1, y2;
        public Biquad(int type, double f0, double q)
        {
            double w = 2 * Math.PI * f0 / Rate, c = Math.Cos(w), al = Math.Sin(w) / (2 * q), a0 = 1 + al;
            if (type == 0) { b0 = al / a0; b2 = -al / a0; }
            else { b0 = b2 = (1 + type * c) / 2 / a0; b1 = -type * (1 + type * c) / a0; }
            a1 = -2 * c / a0; a2 = (1 - al) / a0;
        }
        public double Run(double x)
        {
            double y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = x; y2 = y1; y1 = y;
            return y;
        }
    }
}
