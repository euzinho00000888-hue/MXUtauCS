using System;
using Android.Graphics;

namespace MXUtau;

// Curva de dinâmica (DYN) no painel: o meio é 0 dB, topo +12 dB, fundo -24 dB.
public partial class PianoRoll
{
    float DynY(int tenths) => Height - Panel / 2 - tenths / (tenths > 0 ? 120f : 240f) * Panel / 2;

    void DrawDynamics(Note target, float x, float y)
    {
        if (target == null || x < keyW) return;
        float half = Panel / 2, up = (Height - half - y) / half;
        int value = Math.Clamp((int)(up * (up > 0 ? 120 : 240)), -240, 120);
        if (Math.Abs(value) < 8) value = 0; // encaixa no zero
        int key = Math.Clamp(Tick(x) - target.Start, 0, Math.Max(0, target.Length - 1)) / 30 * 30;
        int from = target == dynNote ? dynKey : key;
        for (int i = Math.Min(from, key); i <= Math.Max(from, key); i += 30) target.Dyn[i] = value;
        dynNote = target; dynKey = key;
    }

    void DrawDynCurve(Canvas c)
    {
        foreach (var n in Project.Current.Notes)
            for (int key = 0; key < n.Length; key += 30)
            {
                float l = X(n.Start + key), r = X(n.Start + Math.Min(key + 30, n.Length));
                if (r < keyW || l > Width) continue;
                float py = DynY(n.Dyn.TryGetValue(key, out var v) ? v : 0);
                Rect(c, Math.Max(l, keyW), py - 2, Math.Max(r, keyW), py + 2, "#4ea6ea");
            }
    }
}
