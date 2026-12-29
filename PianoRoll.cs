using System;
using System.Collections.Generic;
using System.Linq;
using Android.Graphics;
using Android.Views;

namespace MXUtau;

public partial class PianoRoll : View
{
    readonly EditorActivity host;
    readonly Paint paint = new(PaintFlags.AntiAlias);
    readonly Stack<List<Note>> history = new(), future = new();
    public int Grid = 120;
    static readonly string[] Solfa = { "do", "", "re", "", "mi", "fa", "", "sol", "", "la", "", "ti" };
    float sx = 0.2f, scrollX, scrollY, downX, downY, lastX, lastY, keyW, rowH;
    Note hit, selected;
    int origStart, origTone;
    bool moved, resizing, wasSelected;
    public bool Pencil, DrawPitch;
    int lastKey;
    Note bendNote;
    public Note SelectedNote => selected;
    bool volumeDrag;
    float Panel => rowH * 3;
    float WaveH => rowH * 2.5f;
    float Bottom => Panel + WaveH; // altura ocupada por onda + painel
    public bool EditPoints;
    int curveMode, dynKey; // painel: 0 = VOL, 1 = VEL, 2 = DYN
    Note dynNote;
    bool waveTap;
    public System.Collections.Generic.List<TrackWave> Waves; // um valor a cada WaveTicks ticks, do último áudio renderizado
    public double WaveTicks;
    public Func<double> Playhead; // tick atual, ou -1 parado

    public PianoRoll(EditorActivity a) : base(a)
    {
        host = a;
        var d = a.Resources.DisplayMetrics.Density;
        keyW = 56 * d; rowH = 24 * d; sx *= d;
        scrollY = (107 - 76) * rowH;
    }

    List<Note> CopyNotes() => Project.Current.Notes.Select(n => n.Clone()).ToList();
    public void Snapshot() { history.Push(CopyNotes()); future.Clear(); }
    void Restore(Stack<List<Note>> from, Stack<List<Note>> to)
    {
        if (from.Count == 0) return;
        to.Push(CopyNotes()); Project.Current.Notes = from.Pop(); selected = hit = null; Invalidate();
    }
    public void Undo() => Restore(history, future);
    public void Redo() => Restore(future, history);
    public void SwitchTrack(int i) { Project.Current.Track = i; history.Clear(); future.Clear(); selected = hit = null; }

    // Divide a nota selecionada ao meio; a segunda metade continua na vogal.
    public bool Split()
    {
        if (selected == null || selected.Length < 2) return false;
        Snapshot();
        var second = selected.Clone();
        int half = selected.Length / 2;
        second.Start += half; second.Length -= half; selected.Length = half;
        var vowel = Synth.Vowel(second.Lyric);
        if (vowel != "-") second.Lyric = vowel;
        second.Bend = second.Bend.Where(p => p.Key >= half).ToDictionary(p => (p.Key - half) / 30 * 30, p => p.Value);
        second.Dyn = second.Dyn.Where(p => p.Key >= half).ToDictionary(p => (p.Key - half) / 30 * 30, p => p.Value);
        second.Points.Clear(); selected.VibLength = 0;
        Project.Current.Notes.Add(second);
        return true;
    }

    public bool Duplicate()
    {
        if (selected == null) return false;
        Snapshot();
        var copy = selected.Clone(); copy.Start += copy.Length;
        Project.Current.Notes.Add(selected = copy);
        return true;
    }

    public bool DeleteSelected()
    {
        if (selected == null) return false;
        Snapshot(); Project.Current.Notes.Remove(selected); selected = null;
        return true;
    }

    public void Center()
    {
        var notes = Project.Current.Notes;
        if (notes.Count == 0) return;
        scrollX = Math.Max(0, notes.Min(n => n.Start) * sx - keyW);
        scrollY = Math.Clamp((float)(107 - notes.Average(n => n.Tone)) * rowH - (Height - Bottom) / 2, 0, Math.Max(0, 84 * rowH - Height + Bottom));
    }

    public void Zoom(float f) { sx *= f; scrollX *= f; }

    float X(int tick) => keyW + tick * sx - scrollX;
    float Y(int tone) => (107 - tone) * rowH - scrollY;
    int Tick(float x) => (int)((x - keyW + scrollX) / sx);
    int Tone(float y) => Math.Clamp(107 - (int)((y + scrollY) / rowH), 24, 107);

    void Rect(Canvas c, float l, float t, float r, float b, string color)
    {
        paint.Color = Color.ParseColor(color);
        c.DrawRect(l, t, r, b, paint);
    }

    void Text(Canvas c, string s, float x, float y, string color)
    {
        paint.Color = Color.ParseColor(color);
        paint.TextSize = rowH * 0.55f;
        c.DrawText(s, x, y, paint);
    }

    protected override void OnDraw(Canvas c)
    {
        c.DrawColor(Color.ParseColor("#2b2b2b"));
        for (int t = 24; t <= 107; t++)
        {
            bool black = Solfa[t % 12] == "";
            Rect(c, keyW, Y(t), Width, Y(t) + rowH - 1, black ? "#252525" : "#303030");
        }
        int beat = Project.Current.BeatTicks, bar = Project.Current.BarTicks;
        for (int t = Math.Max(0, Tick(keyW) / beat * beat); X(t) < Width; t += beat)
            Rect(c, X(t), 0, X(t) + (t % bar == 0 ? 3 : 1), Height, "#505050");
        foreach (var n in Project.Current.Notes)
        {
            float l = X(n.Start), r = X(n.Start + n.Length), y = Y(n.Tone);
            Rect(c, l, y + 2, r - 2, y + rowH - 2, n == selected ? "#8fd0ff" : "#4ea6ea");
            Text(c, n.Lyric, l + 6, y + rowH * 0.7f, "#ffffff");
            for (float px = r - (r - l) * n.VibLength / 100f; n.VibLength > 0 && px < r - 3; px += 6)
            {
                float wave = y + rowH + 4 * (float)Math.Sin(px / 6);
                Rect(c, px, wave, px + 4, wave + 3, "#ffffff");
            }
            for (int key = 0; key < n.Length; key += 30)
            {
                float py = y + rowH / 2 - (n.Bend.TryGetValue(key, out var cents) ? cents / 100f * rowH : 0);
                Rect(c, X(n.Start + key), py, X(n.Start + key) + 30 * sx, py + 3, "#e0507a");
            }
        }
        if (EditPoints) DrawPoints(c);
        for (int t = 24; t <= 107; t++)
        {
            var s = Solfa[t % 12];
            Rect(c, 0, Y(t), keyW, Y(t) + rowH - 1, s == "" ? "#333333" : "#ee3b73");
            Text(c, $"{s} {"C C#D D#E F F#G G#A A#B ".Substring(t % 12 * 2, 2).Trim()}{t / 12 - 1}", 6, Y(t) + rowH * 0.7f, "#ffffff");
        }
        DrawWave(c);
        Rect(c, 0, Height - Panel, Width, Height, "#202020");
        foreach (var n in Project.Current.Notes)
        {
            float l = Math.Max(keyW, X(n.Start)), r = X(n.Start + n.Length) - 3;
            if (curveMode != 2 && r > l) Rect(c, l, Height - Panel * (curveMode == 1 ? n.Velocity : n.Volume) / 200f, Math.Min(r, l + rowH / 2), Height, "#4ea6ea");
        }
        Rect(c, keyW, Height - Panel / 2, Width, Height - Panel / 2 + 1, "#777777");
        if (curveMode == 2) DrawDynCurve(c);
        Text(c, new[] { "VOL ⇄", "VEL ⇄", "DYN ⇄" }[curveMode], 6, Height - Panel / 2, "#ee3b73");
        Rect(c, keyW, 0, Width, rowH, "#1f1f1f");
        for (int t = Math.Max(0, Tick(keyW) / bar * bar); X(t) < Width; t += bar)
            if (X(t) >= keyW) Text(c, (t / bar + 1).ToString(), X(t) + 6, rowH * 0.7f, "#bbbbbb");
        double now = Playhead?.Invoke() ?? -1;
        if (now >= 0)
        {
            float px = keyW + (float)now * sx - scrollX;
            if (px > Width) scrollX += Width - keyW;
            else if (px >= keyW) Rect(c, px, 0, px + 4, Height, "#ff5c8a");
            PostInvalidateOnAnimation();
        }
    }

    public override bool OnTouchEvent(MotionEvent e)
    {
        float x = e.GetX(), y = e.GetY();
        if (e.Action == MotionEventActions.Down)
        {
            volumeDrag = waveTap = false;
            if (y > Height - Panel && x < keyW) { curveMode = (curveMode + 1) % 3; Invalidate(); return false; }
            volumeDrag = y > Height - Panel;
            waveTap = !volumeDrag && y > Height - Bottom;
            if (volumeDrag) { Snapshot(); dynNote = null; }
            if (waveTap) { downX = x; downY = y; }
        }
        if (volumeDrag)
        {
            var target = Project.Current.Notes.LastOrDefault(n => x >= X(n.Start) && x <= X(n.Start + n.Length));
            if (curveMode == 2) DrawDynamics(target, x, y);
            else if (target != null)
            {
                int value = Math.Clamp((int)((Height - y) / Panel * 200), 0, 200);
                if (curveMode == 1) target.Velocity = value; else target.Volume = value;
            }
            Invalidate();
            return true;
        }
        if (waveTap)
        {
            if (e.Action == MotionEventActions.Up && Math.Abs(x - downX) + Math.Abs(y - downY) < rowH / 2) host.RequestWave();
            return true;
        }
        if (EditPoints) return PointsTouch(e);
        if (DrawPitch && x >= keyW)
        {
            if (e.Action == MotionEventActions.Down) { Snapshot(); bendNote = null; }
            var target = Project.Current.Notes.LastOrDefault(n => x >= X(n.Start) && x < X(n.Start + n.Length));
            if (target != null)
            {
                // a altura de referência é a nota tocada
                int key = Math.Clamp((Tick(x) - target.Start) / 30 * 30, 0, target.Length - 1) / 30 * 30;
                int cents = Math.Clamp((int)((Y(target.Tone) + rowH / 2 - y) / rowH * 100), -1200, 1200);
                int from = target == bendNote ? lastKey : key;
                for (int i = Math.Min(from, key); i <= Math.Max(from, key); i += 30) target.Bend[i] = cents;
                bendNote = target; lastKey = key;
            }
            Invalidate();
            return true;
        }
        if (e.Action == MotionEventActions.Down)
        {
            downX = lastX = x; downY = lastY = y; moved = false;
            hit = x < keyW ? null : Project.Current.Notes.LastOrDefault(n => x >= X(n.Start) && x <= X(n.Start + n.Length) && Tone(y) == n.Tone);
            wasSelected = hit != null && hit == selected;
            selected = hit;
            if (hit != null) { origStart = hit.Start; origTone = hit.Tone; resizing = x > X(hit.Start + hit.Length) - rowH; }
        }
        else if (e.Action == MotionEventActions.Move)
        {
            if (!moved && Math.Abs(x - downX) + Math.Abs(y - downY) < rowH / 2) return true;
            if (!moved && hit != null) Snapshot();
            moved = true;
            if (hit == null)
            {
                scrollX = Math.Max(0, scrollX - (x - lastX));
                scrollY = Math.Clamp(scrollY - (y - lastY), 0, Math.Max(0, 84 * rowH - Height + Bottom));
            }
            else if (resizing) hit.Length = Math.Max(Grid, (Tick(x) - hit.Start + Grid / 2) / Grid * Grid);
            else
            {
                hit.Start = Math.Max(0, (origStart + (int)((x - downX) / sx) + Grid / 2) / Grid * Grid);
                hit.Tone = Math.Clamp(origTone - (int)Math.Round((y - downY) / rowH), 24, 107);
            }
            lastX = x; lastY = y;
        }
        else if (e.Action == MotionEventActions.Up && !moved && x >= keyW)
        {
            var n = hit;
            if (n != null && wasSelected) host.Ask("Letra", n.Lyric, v => { Snapshot(); n.Lyric = v; });
            else if (n == null && Pencil && y > rowH)
            {
                Snapshot();
                Project.Current.Notes.Add(selected = new Note { Start = Tick(x) / Grid * Grid, Length = 480, Tone = Tone(y) });
            }
        }
        Invalidate();
        return true;
    }
}
