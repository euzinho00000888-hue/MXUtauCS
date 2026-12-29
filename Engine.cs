using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MXUtau;

// Porte do núcleo de Renderer.java: marcas de pitch, PSOLA, tempo/crossfade e linha de afinação.
public static partial class Synth
{
    class Src { public int Off, ConsEnd, End; public float Peak; public List<(int Pos, double Per, bool Voiced)> Marks = new(); }
    class Phon { public Note Note; public Oto Oto; public int Index; public double Start, End, Pre, Over, Cons, SegStart, SegEnd; public bool Linked; public Phon Next; }

    const double FrameMs = 5;
    public static volatile bool Cancel;
    public static Action<float> Progress; // 0 a 1

    static float[] RenderTrack(Project project, List<Note> source, ref int missing)
    {
        var notes = source.OrderBy(n => n.Start).ToList();
        double toMs = 60000.0 / project.Bpm / 480;
        int endTick = notes.Count == 0 ? 0 : notes.Max(n => n.Start + n.Length);
        var mix = new float[(int)(endTick * toMs * Rate / 1000) + Rate];

        var phons = new List<Phon>();
        var ext = new List<(Phon P, Note N)>(); // notas "+" prolongam a sílaba anterior
        for (int k = 0; k < notes.Count; k++)
        {
            var n = notes[k];
            bool after = k > 0 && (n.Start - notes[k - 1].Start - notes[k - 1].Length) * toMs <= 5;
            if (after && phons.Count > 0 && n.Lyric.StartsWith("+") && n.Start * toMs - phons[^1].End <= 5)
            {
                phons[^1].End = Math.Max(phons[^1].End, (n.Start + n.Length) * toMs);
                ext.Add((phons[^1], n));
                continue;
            }
            var o = Find(n.Lyric, after && phons.Count > 0 ? Vowel(phons[^1].Note.Lyric) : "-", n.Tone);
            if (o == null || !File.Exists(o.File)) { if (!IsBreath(n.Lyric)) missing++; continue; }
            phons.Add(new Phon { Note = n, Oto = o, Index = k, Start = n.Start * toMs, End = (n.Start + n.Length) * toMs });
        }

        // tempo: preutterance, overlap e onde cada segmento começa e termina
        for (int i = 0; i < phons.Count; i++)
        {
            var p = phons[i];
            var prev = i > 0 ? phons[i - 1] : null;
            p.Linked = prev != null && p.Start - prev.End <= 5;
            if (prev != null) prev.Next = p;
            if (!p.Linked) p.Start = Math.Max(prev?.End + 5 ?? 0, Math.Min(p.End - 40, p.Start + Humanizer.TimingShiftMs(p.Index)));
            double vs = Math.Pow(2, 1 - p.Note.Velocity / 100.0); // velocidade encurta ou alonga a consoante
            p.Pre = Math.Max(0, double.IsNaN(p.Note.Preutter) ? p.Oto.Pre : p.Note.Preutter) * vs;
            p.Over = Math.Max(0, double.IsNaN(p.Note.Overlap) ? p.Oto.Overlap : p.Note.Overlap) * vs;
            p.Cons = Math.Max(0, p.Oto.Consonant) * vs;
            if (p.Linked && p.Pre > 0)
            {
                double f = Math.Min(1, 0.5 * (p.Start - prev.Start) / p.Pre);
                p.Pre *= f; p.Over *= f; p.Cons *= f;
            }
            p.SegStart = p.Start - p.Pre;
        }
        foreach (var p in phons)
        {
            p.SegEnd = p.Next is { Linked: true } x ? x.SegStart + x.Over : p.End + 20;
            p.SegEnd = Math.Max(p.SegEnd, p.SegStart + p.Cons + 10);
        }

        var tone = BuildTone(phons, ext, toMs);
        var cache = new Dictionary<string, float[]>();
        var sources = new Dictionary<Oto, Src>();
        int first = 0;
        for (int i = 0; i < phons.Count; i++)
        {
            if (Cancel) throw new OperationCanceledException();
            Progress?.Invoke((Humanizer.Track + i / (float)phons.Count) / Math.Max(1, project.Tracks.Count));
            var p = phons[i];
            if (p.Start - (i > 0 ? phons[i - 1].End : 0) > 60) first = i;
            if (!cache.TryGetValue(p.Oto.File, out var wav)) cache[p.Oto.File] = wav = ReadWav(p.Oto.File);
            if (!sources.TryGetValue(p.Oto, out var src)) sources[p.Oto] = src = Analyse(p.Oto, wav);
            int last = i;
            while (last + 1 < phons.Count && phons[last + 1].Start - phons[last].End <= 60) last++;
            Psola(p, src, wav, tone, mix, phons[first].Start, phons[last].End, phons[first].Index);
        }
        ApplyDynamics(mix, notes, toMs * Rate / 1000);
        AddBreaths(mix, notes, toMs * Rate / 1000);
        return mix;
    }

    // Curva DYN: ganho em décimos de dB, interpolado a cada 30 ticks para não estalar.
    static void ApplyDynamics(float[] mix, List<Note> notes, double samplesPerTick)
    {
        var db = new Dictionary<int, int>();
        foreach (var n in notes)
            foreach (var p in n.Dyn) if (p.Key < n.Length) db[(n.Start + p.Key) / 30] = p.Value;
        if (db.Count == 0) return;
        for (int i = 0; i < mix.Length; i++)
        {
            double pos = i / samplesPerTick / 30;
            int k = (int)pos;
            db.TryGetValue(k, out var a); db.TryGetValue(k + 1, out var b);
            if (a != 0 || b != 0) mix[i] *= (float)Math.Pow(10, (a + (b - a) * (pos - k)) / 200);
        }
    }

    // Afinação em semitons MIDI a cada 5 ms, com portamento entre notas ligadas.
    static float[] BuildTone(List<Phon> phons, List<(Phon P, Note N)> ext, double toMs)
    {
        double total = phons.Count == 0 ? 0 : phons.Max(p => p.SegEnd);
        var tone = new float[(int)(total / FrameMs) + 4];
        if (phons.Count == 0) return tone;
        int Frame(double ms) => (int)Math.Clamp(ms / FrameMs, 0, tone.Length - 1);
        var set = new bool[tone.Length];
        for (int i = 0; i < phons.Count; i++)
        {
            var p = phons[i];
            var n = p.Note;
            var prev = i > 0 ? phons[i - 1].Note : null;
            for (int f = Frame(p.Start); f < Frame(p.End); f++) { tone[f] = n.Tone; set[f] = true; }

            var pts = n.Points.Count > 0 ? n.Points.Select(q => q.Copy()).ToList()
                : new List<PitchPoint> { new() { X = -25 }, new() { X = 25 } };
            if (p.Linked && n.SnapFirst) pts[0].Y = (prev.Tone - n.Tone) * 10.0;
            if (pts.Count >= 2 && (p.Linked || n.Points.Count > 0))
                for (int f = Frame(p.Start + pts[0].X), seg = 0; f <= Frame(p.Start + pts[^1].X); f++)
                {
                    double ms = f * FrameMs - p.Start;
                    if (ms < pts[0].X || ms > pts[^1].X) continue;
                    while (seg + 2 < pts.Count && ms > pts[seg + 1].X) seg++;
                    PitchPoint a = pts[seg], b = pts[seg + 1];
                    double u = b.X == a.X ? 1 : Math.Clamp((ms - a.X) / (b.X - a.X), 0, 1);
                    double curve = Pitch.Ease(a.Shape, u);
                    tone[f] = (float)(n.Tone + (a.Y + (b.Y - a.Y) * curve) / 10);
                    set[f] = true;
                }

            double dur = p.End - p.Start, vibStart = dur * (1 - n.VibLength / 100.0);
            if (n.VibLength > 0)
                for (int f = Frame(p.Start + vibStart); f < Frame(p.End); f++)
                {
                    double u = f * FrameMs - p.Start - vibStart, vl = dur - vibStart, env = 1;
                    if (n.VibIn > 0) env = Math.Min(env, u / (vl * n.VibIn / 100.0));
                    if (n.VibOut > 0) env = Math.Min(env, (vl - u) / (vl * n.VibOut / 100.0));
                    tone[f] += (float)(n.VibDepth / 100.0 * Math.Clamp(env, 0, 1) * Math.Sin(2 * Math.PI * u / Math.Max(30, n.VibPeriod)));
                }
        }

        // altura das notas "+": desliza 60 ms a partir da nota anterior
        Phon owner = null;
        int last = 0;
        foreach (var (p, n) in ext)
        {
            if (p != owner) { owner = p; last = 0; }
            int off = n.Tone - p.Note.Tone;
            double s = n.Start * toMs;
            for (int f = Frame(s); f < Frame(p.End); f++)
                if (f * FrameMs < (n.Start + n.Length) * toMs)
                    tone[f] += (float)(last + (off - last) * Math.Clamp((f * FrameMs - s) / 60, 0, 1));
            last = off;
        }

        // pausas mantêm a altura vizinha
        int first = Array.IndexOf(set, true);
        if (first < 0) { Array.Fill(tone, phons[0].Note.Tone); return tone; }
        for (int f = 0; f < tone.Length; f++) if (!set[f]) tone[f] = f < first ? tone[first] : tone[f - 1];

        // curva desenhada (pitd) e humanizador
        for (int f = 0, i = 0; f < tone.Length; f++)
        {
            double ms = f * FrameMs;
            while (i + 1 < phons.Count && ms >= phons[i + 1].Start) i++;
            var p = phons[i];
            double dur = p.End - p.Start;
            tone[f] += (float)(Pitch.Semitones(p.Note, ms / toMs)
                + Humanizer.Offset(p.Index, ms, Math.Clamp(ms - p.Start, 0, dur), dur, p.Linked, p.Next is { Linked: true }, p.Note.VibLength > 0));
        }
        return tone;
    }

    static Src Analyse(Oto o, float[] wav)
    {
        int len = wav.Length;
        var s = new Src { Off = (int)Math.Clamp(o.Offset * Rate / 1000, 0, Math.Max(0, len - 1)) };
        int end = o.Cutoff < 0 ? s.Off + (int)(-o.Cutoff * Rate / 1000) : len - (int)(o.Cutoff * Rate / 1000);
        end = Math.Min(len, end);
        if (end <= s.Off + 441) end = len;
        s.End = end;
        s.ConsEnd = Math.Max(s.Off, Math.Min(s.Off + (int)(Math.Max(0, o.Consonant) * Rate / 1000), end - 1));
        for (int i = s.Off; i < end; i++) s.Peak = Math.Max(s.Peak, Math.Abs(wav[i]));

        const int D = 4, sr = Rate / D, hop = sr / 100, w = sr * 30 / 1000, lagMin = sr / 800, lagMax = sr / 70;
        int a0 = Math.Max(0, s.Off - 441), a1 = Math.Min(len, end + 441), n2 = (a1 - a0) / D;
        if (n2 < 64) return s;
        var ds = new float[n2];
        for (int i = 0; i < n2 * D; i++) ds[i / D] += wav[a0 + i] / D;

        // período por quadro (0 = sem voz)
        var fp = new double[Math.Max(1, n2 / hop)];
        var nr = new double[lagMax + 2];
        for (int f = 0; f < fp.Length; f++)
        {
            int j0 = Math.Max(0, f * hop - w / 2), j1 = Math.Min(n2 - lagMax - 1, j0 + w);
            if (j1 - j0 < w / 2) continue;
            double e0 = 0, best = 0;
            for (int j = j0; j < j1; j++) e0 += ds[j] * ds[j];
            if (e0 < 1e-6) continue;
            for (int lag = lagMin - 1; lag <= lagMax + 1; lag++)
            {
                double r = 0, el = 0;
                for (int j = j0; j < j1; j++) { r += ds[j] * ds[j + lag]; el += ds[j + lag] * ds[j + lag]; }
                nr[lag] = el > 1e-9 ? r / Math.Sqrt(e0 * el) : 0;
                if (lag >= lagMin && lag <= lagMax) best = Math.Max(best, nr[lag]);
            }
            if (best < 0.45) continue;
            for (int lag = lagMin; lag <= lagMax; lag++)
            {
                double a = nr[lag - 1], b = nr[lag], c = nr[lag + 1];
                if (b < 0.85 * best || b < a || b < c) continue;
                double den = a - 2 * b + c;
                fp[f] = (lag + (Math.Abs(den) > 1e-9 ? Math.Clamp(0.5 * (a - c) / den, -1, 1) : 0)) * D;
                break;
            }
        }
        var voicedPer = fp.Where(v => v > 0).OrderBy(v => v).ToList();
        double def = voicedPer.Count > 0 ? voicedPer[voicedPer.Count / 2] : 441;

        double pos = a0;
        while (pos < a1)
        {
            double per = fp[Math.Clamp((int)((pos - a0) / D / hop), 0, fp.Length - 1)];
            bool voiced = per > 0;
            if (!voiced) per = def;
            int at = (int)Math.Round(pos);
            if (voiced)
            {
                int rr = (int)(per / 4), best = at;
                float bv = float.MinValue;
                for (int i = Math.Max(0, at - rr); i <= Math.Min(len - 1, at + rr); i++)
                    if (wav[i] > bv) { bv = wav[i]; best = i; }
                at = best;
            }
            s.Marks.Add((at, per, voiced));
            pos = at + per;
        }
        return s;
    }

    static void Psola(Phon p, Src src, float[] wav, float[] tone, float[] mix, double phraseStart, double phraseEnd, int phraseId)
    {
        int len = (int)Math.Ceiling((p.SegEnd - p.SegStart) * Rate / 1000);
        if (src.Peak < 1e-4f || src.Marks.Count == 0 || len < 16) return;
        var seg = new float[len];
        int cs = src.ConsEnd - src.Off;
        double cons = cs <= 0 ? 0 : p.Cons * Rate / 1000;
        // a vogal só é esticada no miolo (40% a 80%), preservando ataque e final
        double v = Math.Max(1, src.End - src.ConsEnd), need = len - cons, w0 = 0.4 * v, w1 = 0.8 * v, extra = need - v;
        double t = 0;
        int k = 0;
        while (t < len)
        {
            double a, u = t - cons;
            if (cs > 0 && t < cons) a = src.Off + t * cs / cons;
            else if (need <= v || u < w0) a = src.ConsEnd + u;
            else if (u < w1 + extra) a = src.ConsEnd + w0 + (u - w0) * (w1 - w0) / (w1 - w0 + extra);
            else a = src.ConsEnd + u - extra;
            while (k + 1 < src.Marks.Count && Math.Abs(src.Marks[k + 1].Pos - a) <= Math.Abs(src.Marks[k].Pos - a)) k++;
            while (k > 0 && Math.Abs(src.Marks[k - 1].Pos - a) < Math.Abs(src.Marks[k].Pos - a)) k--;
            var m = src.Marks[k];
            double ts = Math.Max(8, m.Per), syn = ts;
            if (m.Voiced)
            {
                double f = Math.Max(0, (p.SegStart + t * 1000 / Rate) / FrameMs);
                int i0 = Math.Min(tone.Length - 1, (int)f), i1 = Math.Min(tone.Length - 1, i0 + 1);
                double midi = tone[i0] + (tone[i1] - tone[i0]) * (f - (int)f);
                syn = Math.Clamp(Rate / (440 * Math.Pow(2, (midi - 69) / 12)), 20, Rate / 40.0);
            }
            int half = (int)Math.Round(ts), ti = (int)Math.Round(t);
            double gain = Math.Clamp(syn / ts, 0.25, 4);
            for (int i = -half; i <= half; i++)
            {
                int si = m.Pos + i, di = ti + i;
                if (si < 0 || si >= wav.Length || di < 0 || di >= len) continue;
                seg[di] += (float)(wav[si] * 0.5 * (1 + Math.Cos(Math.PI * i / half)) * gain);
            }
            t += syn;
        }

        double g = Math.Clamp(0.8 / src.Peak, 0.2, 3) * p.Note.Volume / 100.0;
        int fadeIn = Math.Min(len / 2, (int)(Math.Max(3, p.Linked ? p.Over : 3) * Rate / 1000));
        int fadeOut = Math.Min(len / 2, (int)((p.Next is { Linked: true } x ? Math.Max(3, x.Over) : 25) * Rate / 1000));
        int start = (int)Math.Round(p.SegStart * Rate / 1000);
        for (int i = 0; i < len; i++)
        {
            int d = start + i;
            if (d < 0 || d >= mix.Length) continue;
            double ms = d * 1000.0 / Rate, e = g * Humanizer.Gain(p.Index, phraseId, ms, (ms - phraseStart) / Math.Max(1, phraseEnd - phraseStart));
            if (i < fadeIn) e *= i / (double)fadeIn;
            if (len - 1 - i < fadeOut) e *= (len - 1 - i) / (double)fadeOut;
            mix[d] += (float)(seg[i] * e);
        }
    }
}
