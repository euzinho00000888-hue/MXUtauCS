using System;
using System.Collections.Generic;
using System.Linq;
using Android.Graphics;
using Android.Views;

namespace MXUtau;

// Onda de uma faixa: mínimo e máximo por bloco de amostras.
public class TrackWave
{
    public const int Block = 256;
    public int Track;
    public float[] Min, Max;

    public static TrackWave From(int track, float[] samples)
    {
        var w = new TrackWave { Track = track, Min = new float[samples.Length / Block + 1], Max = new float[samples.Length / Block + 1] };
        for (int i = 0; i < samples.Length; i++)
        {
            float v = Math.Clamp(samples[i], -1, 1);
            if (v < w.Min[i / Block]) w.Min[i / Block] = v;
            if (v > w.Max[i / Block]) w.Max[i / Block] = v;
        }
        return w;
    }
}

// Onda do áudio e edição dos pontos de pitch na tela.
public partial class PianoRoll
{
    static readonly string[] TrackColors = { "4c8dff", "22d3ee", "8b6cff", "34e3a5", "ff6fb5", "ffb547" };
    int drag = -1;
    bool dragged;

    static double MsPerTick => 60000.0 / (Project.Current.Bpm * 480);

    void DrawWave(Canvas c)
    {
        float top = Height - Bottom, mid = top + WaveH / 2, amp = WaveH / 2 - 3;
        Rect(c, 0, top, Width, Height - Panel, "#0a1022");
        if (Waves == null) Text(c, "Toque aqui para gerar a onda", keyW + 12, mid, "#6e7fae");
        else
            // a faixa atual é desenhada por último e mais forte
            foreach (var w in Waves.OrderBy(w => w.Track == Project.Current.Track))
            {
                var color = (w.Track == Project.Current.Track ? "#e1" : "#5a") + TrackColors[w.Track % TrackColors.Length];
                for (float px = keyW; px < Width; px += 2)
                {
                    int a = (int)(Tick(px) / WaveTicks), b = Math.Max(a, (int)(Tick(px + 2) / WaveTicks) - 1);
                    if (a >= w.Max.Length) break;
                    float lo = 0, hi = 0;
                    for (int i = Math.Max(0, a); i <= Math.Min(b, w.Max.Length - 1); i++) { lo = Math.Min(lo, w.Min[i]); hi = Math.Max(hi, w.Max[i]); }
                    if (hi > lo) Rect(c, px, mid - hi * amp, px + 2, mid - lo * amp + 1, color);
                }
            }
        Rect(c, 0, top, keyW, Height - Panel, "#0f172e");
        Text(c, "onda", 6, mid, "#93a3cc");
    }

    // Os pontos como o motor os usa (padrão e encaixe na nota anterior incluídos).
    List<PitchPoint> Shown(Note n)
    {
        var pts = n.Points.Count > 0 ? n.Points.Select(p => p.Copy()).ToList()
            : new List<PitchPoint> { new() { X = -25 }, new() { X = 25 } };
        var prev = Project.Current.Notes.Where(o => o != n && o.Start < n.Start).OrderBy(o => o.Start).LastOrDefault();
        if (n.SnapFirst && prev != null && (n.Start - prev.Start - prev.Length) * MsPerTick <= 5)
            pts[0].Y = (prev.Tone - n.Tone) * 10.0;
        return pts;
    }

    float PointX(Note n, double ms) => keyW + (float)((n.Start + ms / MsPerTick) * sx) - scrollX;
    float PointY(Note n, double y) => Y(n.Tone) + rowH / 2 - (float)(y / 10) * rowH;

    void DrawPoints(Canvas c)
    {
        var n = selected;
        if (n == null) return;
        var pts = Shown(n);
        paint.Color = Color.White;
        paint.StrokeWidth = rowH * 0.08f;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            PitchPoint a = pts[i], b = pts[i + 1];
            float lastPx = PointX(n, a.X), lastPy = PointY(n, a.Y);
            for (int k = 1; k <= 16; k++)
            {
                double u = k / 16.0;
                float px = PointX(n, a.X + (b.X - a.X) * u), py = PointY(n, a.Y + (b.Y - a.Y) * Pitch.Ease(a.Shape, u));
                c.DrawLine(lastPx, lastPy, px, py, paint);
                lastPx = px; lastPy = py;
            }
        }
        foreach (var p in pts) c.DrawCircle(PointX(n, p.X), PointY(n, p.Y), rowH * 0.22f, paint);
    }

    bool PointsTouch(MotionEvent e)
    {
        float x = e.GetX(), y = e.GetY();
        var n = selected;
        if (e.Action == MotionEventActions.Down)
        {
            downX = lastX = x; downY = lastY = y; moved = dragged = false; drag = -1;
            if (n == null) return true;
            var pts = Shown(n);
            float best = rowH * rowH; // raio de toque: uma linha
            for (int i = 0; i < pts.Count; i++)
            {
                float dx = PointX(n, pts[i].X) - x, dy = PointY(n, pts[i].Y) - y, d = dx * dx + dy * dy;
                if (d < best) { best = d; drag = i; }
            }
        }
        else if (e.Action == MotionEventActions.Move)
        {
            if (!moved && Math.Abs(x - downX) + Math.Abs(y - downY) < rowH / 3) return true;
            moved = true;
            if (drag < 0)
            {
                scrollX = Math.Max(0, scrollX - (x - lastX));
                scrollY = Math.Clamp(scrollY - (y - lastY), 0, Math.Max(0, 84 * rowH - Height + Bottom));
            }
            else
            {
                if (!dragged) { Snapshot(); if (n.Points.Count == 0) n.Points = Shown(n); dragged = true; }
                var p = n.Points[drag];
                double ms = ((x - keyW + scrollX) / sx - n.Start) * MsPerTick;
                double lo = drag > 0 ? n.Points[drag - 1].X : -500;
                double hi = drag + 1 < n.Points.Count ? n.Points[drag + 1].X : n.Length * MsPerTick + 500;
                p.X = Math.Round(Math.Clamp(ms, lo, Math.Max(lo, hi)), 1);
                p.Y = Math.Round(Math.Clamp((Y(n.Tone) + rowH / 2 - y) / rowH * 10, -120, 120), 1);
                // arrastar o primeiro ponto solta o encaixe na nota anterior
                if (drag == 0) n.SnapFirst = false;
                else if (n.SnapFirst) n.Points[0].Y = Shown(n)[0].Y;
            }
            lastX = x; lastY = y;
        }
        else if (e.Action == MotionEventActions.Up && !moved)
        {
            if (drag >= 0)
            {
                if (n.Points.Count == 0) { Snapshot(); n.Points = Shown(n); }
                host.OpenPointMenu(n, drag);
            }
            else if (!AddPoint(n, x, y))
                selected = Project.Current.Notes.LastOrDefault(o => x >= X(o.Start) && x <= X(o.Start + o.Length) && Tone(y) == o.Tone);
        }
        Invalidate();
        return true;
    }

    // Toque em cima da linha cria um ponto novo ali.
    bool AddPoint(Note n, float x, float y)
    {
        if (n == null) return false;
        var pts = Shown(n);
        double ms = ((x - keyW + scrollX) / sx - n.Start) * MsPerTick;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            PitchPoint a = pts[i], b = pts[i + 1];
            if (ms <= a.X || ms >= b.X) continue;
            double value = a.Y + (b.Y - a.Y) * Pitch.Ease(a.Shape, (ms - a.X) / (b.X - a.X));
            if (Math.Abs(PointY(n, value) - y) > rowH * 0.6f) return false;
            Snapshot();
            n.Points = pts;
            n.Points.Insert(i + 1, new PitchPoint { X = Math.Round(ms, 1), Y = Math.Round(value, 1), Shape = a.Shape });
            return true;
        }
        return false;
    }
}
