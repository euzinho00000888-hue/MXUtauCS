using System;

namespace MXUtau;

// Porte parcial de Humanizer.java: deriva, tremor, vibrato automático, entrada e queda.
public static class Humanizer
{
    public static bool On;
    public static int Amount = 50, Drift = 50, Jitter = 40, Vibrato = 50, Attack = 50, Dynamics = 50, Timing, Seed = 1, Track;

    static long S(int salt) => Seed * 7919L + Track * 104729L + salt * 1299709L;
    static double K(int control) => Amount / 50.0 * (control / 50.0);

    public static double TimingShiftMs(int note) =>
        On && Timing > 0 ? System.Math.Min(40, Timing * System.Math.Max(0.2, Amount / 50.0)) * Rnd(S(8), note) : 0;

    // Ganho linear: variação entre notas, ondulação lenta e contorno de frase.
    public static float Gain(int note, int phraseStart, double total, double phraseU)
    {
        double dk = On ? K(Dynamics) : 0;
        if (dk <= 0) return 1;
        double db = 0.9 * dk * Noise(S(6), total / 450) + dk * Rnd(S(7), note + phraseStart * 31L)
            + 1.4 * dk * (System.Math.Sin(System.Math.PI * System.Math.Clamp(phraseU, 0, 1)) - 0.4);
        return (float)System.Math.Pow(10, db / 20);
    }

    static double Rnd(long seed, long k)
    {
        unchecked
        {
            ulong z = (ulong)seed * 0x9E3779B97F4A7C15UL + (ulong)k * 0xBF58476D1CE4E5B9UL + 0x632BE59BD9B4E019UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (z >> 11) / (double)(1UL << 53) * 2 - 1;
        }
    }

    internal static double Noise(long seed, double x)
    {
        long i = (long)Math.Floor(x);
        double u = x - i, s = u * u * (3 - 2 * u), a = Rnd(seed, i);
        return a + (Rnd(seed, i + 1) - a) * s;
    }

    // Desvio em semitons. total = tempo na música; u = tempo dentro da nota (ms).
    public static double Offset(int note, double total, double u, double dur, bool linked, bool nextLinked, bool hasVibrato)
    {
        if (!On || Amount <= 0) return 0;
        double v = 0.09 * K(Drift) * (0.75 * Noise(S(1), total / 380) + 0.25 * Noise(S(2), total / 140)) + 0.025 * K(Jitter) * Noise(S(3), total / 18);
        v += 0.05 * K(Drift) * Rnd(S(4), note);
        double delay = Math.Max(260, 0.38 * dur);
        if (!hasVibrato && dur >= 500 && u >= delay)
        {
            double rate = 5.2 + 0.7 * Rnd(S(5), note * 2L);
            double depth = K(Vibrato) * (0.20 + 0.07 * Rnd(S(5), note * 2L + 1)) * Math.Clamp((dur - 350) / 700, 0.35, 1);
            double env = Math.Min(1, (u - delay) / 220) * Math.Clamp((dur - u) / 120, 0, 1);
            v += depth * env * Math.Sin(2 * Math.PI * rate * (u - delay) / 1000);
        }
        if (!linked && u >= 0 && u < 110) v -= 0.35 * K(Attack) * Math.Pow(1 - u / 110, 2);
        if (!nextLinked && dur >= 200 && u > dur - 70) v -= 0.22 * K(Attack) * Math.Pow((u - dur + 70) / 70, 2);
        return v;
    }
}
