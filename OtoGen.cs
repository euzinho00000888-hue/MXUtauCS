using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MXUtau;

// Porte da análise de OtoGenerator.java: energia + vozeamento, CV e VCV.
public static partial class Synth
{
    const int Hop = 220, Win = 882, Dec = 8;
    const double HopMs = 5.0;

    public static List<string> OtoSkipped = new();
    public static string OtoPrefix = "", OtoSuffix = "";
    public static bool OtoVcv = true;

    // kana: 0 = nome do arquivo, 1 = hiragana, 2 = romaji. addMissing mantém as linhas já existentes.
    public static int GenerateOto(string root, int kana = 0, bool addMissing = false)
    {
        int written = 0;
        OtoSkipped.Clear();
        var groups = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(f).StartsWith("."))
            .GroupBy(f => Path.GetDirectoryName(f));
        foreach (var group in groups)
        {
            var text = new StringBuilder();
            var ini = Path.Combine(group.Key, "oto.ini");
            var old = "";
            var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (addMissing && File.Exists(ini))
            {
                var raw = File.ReadAllBytes(ini);
                try { old = new UTF8Encoding(false, true).GetString(raw); }
                catch (DecoderFallbackException) { old = Sjis.GetString(raw); }
                old = old.TrimStart('\uFEFF');
                foreach (var line in old.Split('\n')) have.Add(line.Split('=')[0].Trim());
                if (old != "" && !old.EndsWith("\n")) old += "\n";
            }
            foreach (var file in group.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                if (have.Contains(Path.GetFileName(file))) continue;
                float[] x;
                try { x = ReadWav(file); } catch { OtoSkipped.Add(Path.GetFileName(file) + " (ilegível)"); continue; }
                if (x.Length > Rate * 8) { OtoSkipped.Add(Path.GetFileName(file) + " (mais de 8 s)"); continue; }
                var alias = Path.GetFileNameWithoutExtension(file).Trim().TrimStart('_');
                if (alias.Length > 2 && alias[1] == '_' && "aiueonN-".Contains(alias[0])) alias = alias[0] + " " + alias.Substring(2);
                if (alias == "") continue;
                var parts = alias.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                bool vcv = OtoVcv && parts.Length == 2 && parts[0].Length == 1 && "aiueonNあいうえおんアイウエオン".Contains(parts[0]);
                var v = Analyze(x, vcv);
                if (v == null) { OtoSkipped.Add(Path.GetFileName(file) + " (curto ou mudo)"); continue; }
                bool isKana = alias.Any(c => c >= 0x3041 && c <= 0x30FF);
                if (kana == 1 && !isKana || kana == 2 && isKana) alias = Kana.Toggle(alias);
                written++;
                text.Append(Path.GetFileName(file)).Append('=').Append(OtoPrefix).Append(alias).Append(OtoSuffix);
                foreach (var d in v) text.Append(',').Append(d.ToString("0.#", CultureInfo.InvariantCulture));
                text.Append('\n');
            }
            if (text.Length == 0) continue;
            // UTAU espera Shift-JIS; UTF-8 só se algum caractere não couber.
            var s = old + text;
            var bytes = Sjis.GetBytes(s);
            if (Sjis.GetString(bytes) != s) bytes = new UTF8Encoding(false).GetBytes(s);
            if (File.Exists(ini)) // cópia de segurança sem sobrescrever as anteriores
            {
                int i = 1;
                while (File.Exists(ini + ".bak" + i)) i++;
                File.Copy(ini, ini + ".bak" + i);
            }
            File.WriteAllBytes(ini, bytes);
        }
        return written;
    }

    // Devolve { offset, consoante, cutoff, preutterance, overlap } em ms, ou null se não houver som.
    static double[] Analyze(float[] x, bool vcv)
    {
        int nF = x.Length / Hop;
        if (nF < 8) return null;
        var rms = new double[nF];
        for (int f = 0; f < nF; f++)
        {
            int c = f * Hop + Hop / 2, a = Math.Max(0, c - Win / 2), z = Math.Min(x.Length, c + Win / 2);
            double acc = 0;
            for (int i = a; i < z; i++) acc += x[i] * x[i];
            rms[f] = Math.Sqrt(acc / Math.Max(1, z - a));
        }
        var e = rms.Select((_, f) => rms.Skip(Math.Max(0, f - 1)).Take(f == 0 || f == nF - 1 ? 2 : 3).Average()).ToArray();
        double peak = e.Max();
        if (peak < 0.002) return null;
        double floor = Math.Min(e.OrderBy(v => v).ElementAt((int)(nF * 0.10)), peak * 0.03);
        double thrOn = Math.Max(floor * 2.5, peak * 0.02), thrEnd = Math.Max(floor * 2.5, peak * 0.035);
        int s0 = -1;
        for (int f = 0; f + 1 < nF; f++) if (e[f] > thrOn && e[f + 1] > thrOn * 0.8) { s0 = f; break; }
        int e0 = Array.FindLastIndex(e, v => v > thrEnd);
        if (s0 < 0 || e0 <= s0 + 2) return null;

        // início real do som, no nível da amostra
        int from = Math.Max(0, (s0 - 1) * Hop - Win / 2), to = Math.Min(x.Length, (s0 + 3) * Hop + Win);
        float pk = 0;
        for (int i = from; i < to; i++) pk = Math.Max(pk, Math.Abs(x[i]));
        double onset = s0 * HopMs, thr = Math.Max(floor * 4, pk * 0.04);
        for (int i = from; i < to; i++) if (Math.Abs(x[i]) >= thr) { onset = i * 1000.0 / Rate; break; }

        double fileMs = x.Length * 1000.0 / Rate, off = Math.Max(0, onset - 10);
        double soundEnd = Math.Min(fileMs, e0 * HopMs + 12), len = soundEnd - off;
        double cutoff = -Math.Max(40, Math.Min(fileMs - off, len + 15));

        double[] Finish(double pre, double cons, double over)
        {
            cons = Math.Max(pre, Math.Min(cons, Math.Max(pre, len - 30)));
            return new[] { off, cons, cutoff, pre, Math.Min(over, pre) };
        }

        // trechos vozeados fortes
        var voiced = Voicing(x, e, peak, thrOn, s0, e0);
        var runs = new List<(int A, int B)>();
        int rs = -1, gap = 0;
        for (int f = s0; f <= e0 + 1; f++)
        {
            if (f <= e0 && voiced[f] && e[f] >= 0.2 * peak) { if (rs < 0) rs = f; gap = 0; }
            else if (rs >= 0 && (++gap > 1 || f > e0))
            {
                if (f - gap - rs + 1 >= 4) runs.Add((rs, f - gap));
                rs = -1; gap = 0;
            }
        }
        if (runs.Count == 0) // sem vogal: divide proporcionalmente
        {
            double p = Math.Max(8, len * 0.3);
            return Finish(p, Math.Max(p + 10, len * 0.45), Math.Max(3, p / 3));
        }

        int ArgMax((int A, int B) r) => Enumerable.Range(r.A, r.B - r.A + 1).OrderByDescending(f => e[f]).First();
        double Median((int A, int B) r) => e.Skip(r.A).Take(r.B - r.A + 1).OrderBy(v => v).ElementAt((r.B - r.A + 1) / 2);
        bool Voiced(int f) => f >= 0 && f < nF && voiced[f];
        // onde a vogal fica firme, voltando a partir do pico
        int StableStart((int A, int B) r)
        {
            int top = ArgMax(r), f = top, min = top;
            double reference = 0.5 * (Median(r) + e[top]);
            while (f - 1 >= 0 && f - 1 >= r.A - 12 && e[f - 1] >= 0.5 * reference && (Voiced(f - 1) || Voiced(f - 2)))
            {
                f--;
                if (e[f] < e[min]) min = f;
                else if (e[f] > e[min] * 1.25 && e[min] < 0.75 * e[top] && top - min >= 3) return min;
            }
            return f;
        }
        int StableEnd((int A, int B) r)
        {
            int f = ArgMax(r);
            double reference = Median(r);
            while (f + 1 < nF && f + 1 <= r.B + 6 && e[f + 1] >= 0.5 * reference && (Voiced(f + 1) || Voiced(f + 2))) f++;
            return f + 1;
        }

        if (vcv && runs.Count >= 2 && runs[^1].A > runs[0].B + 1)
        {
            int c0 = StableEnd(runs[0]), b2 = StableStart(runs[^1]);
            if (c0 < b2)
            {
                double p = Math.Max(10, c0 * HopMs - off);
                return Finish(p, Math.Max(p + 15, b2 * HopMs - off + 15), Math.Max(5, p * 0.45));
            }
        }
        var best = runs.OrderByDescending(r => e.Skip(r.A).Take(r.B - r.A + 1).Sum(v => v * v)).First();
        double pre = Math.Max(8, StableStart(best) * HopMs - off - 6);
        return Finish(pre, pre + 30, Math.Max(2, pre / 3));
    }

    // Autocorrelação normalizada a cada 10 ms.
    static bool[] Voicing(float[] x, double[] e, double peak, double thrOn, int s0, int e0)
    {
        int nF = e.Length, n2 = x.Length / Dec, sr = Rate / Dec, lagMin = Math.Max(2, sr / 800), lagMax = sr / 70, w = sr * 24 / 1000;
        var ds = new float[n2];
        for (int i = 0; i < n2 * Dec; i++) ds[i / Dec] += x[i] / Dec;
        var voiced = new bool[nF];
        double minE = Math.Max(thrOn * 1.2, peak * 0.03);
        for (int f = Math.Max(0, s0 - 2); f <= Math.Min(nF - 1, e0 + 2); f += 2)
        {
            int j0 = (f * Hop + Hop / 2) / Dec - w / 2, j1 = j0 + w;
            if (e[f] < minE || j0 < 0 || j1 + lagMax + 1 >= n2) continue;
            double e00 = 0, best = 0;
            for (int j = j0; j < j1; j++) e00 += ds[j] * ds[j];
            if (e00 < 1e-9) continue;
            for (int lag = lagMin; lag <= lagMax; lag++)
            {
                double rr = 0, el = 0;
                for (int j = j0; j < j1; j++) { rr += ds[j] * ds[j + lag]; el += ds[j + lag] * ds[j + lag]; }
                if (el > 1e-9) best = Math.Max(best, rr / Math.Sqrt(e00 * el));
            }
            voiced[f] = best >= 0.55;
            if (f + 1 < nF && e[f + 1] >= minE) voiced[f + 1] = voiced[f];
        }
        return voiced;
    }
}
