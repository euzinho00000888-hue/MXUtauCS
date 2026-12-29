using System.Collections.Generic;
using System.Linq;

namespace MXUtau;

// Curva de afinação desenhada: centésimos por tick relativo à nota (passo de 30).
public static class Pitch
{
    // Interpolação entre dois pontos de pitch (u de 0 a 1), conforme a forma.
    public static double Ease(string shape, double u) =>
        shape == "l" ? u : shape == "i" ? 1 - System.Math.Cos(u * System.Math.PI / 2)
        : shape == "o" ? System.Math.Sin(u * System.Math.PI / 2) : (1 - System.Math.Cos(u * System.Math.PI)) / 2;

    public static double Semitones(Note n, double tick) =>
        n.Bend.TryGetValue((int)(tick - n.Start) / 30 * 30, out var c) && tick >= n.Start ? c / 100.0 : 0;

    public static void Import(List<Note> notes, List<int> xs, List<int> ys, System.Func<Note, Dictionary<int, int>> curve)
    {
        int count = System.Math.Min(xs.Count, ys.Count);
        foreach (var n in notes)
            for (int key = 0, i = 0; key < n.Length; key += 30)
            {
                int x = n.Start + key;
                while (i + 1 < count && xs[i + 1] <= x) i++;
                if (i + 1 >= count || xs[i] > x) continue;
                int c = ys[i] + (ys[i + 1] - ys[i]) * (x - xs[i]) / (xs[i + 1] - xs[i]);
                if (c != 0) curve(n)[key] = c;
            }
    }

    public static string Export(List<Note> notes)
    {
        var s = Curve(notes, n => n.Bend, "pitd") + Curve(notes, n => n.Dyn, "dyn");
        return s == "" ? "" : "  curves:\n" + s;
    }

    static string Curve(List<Note> notes, System.Func<Note, Dictionary<int, int>> curve, string abbr)
    {
        var points = new SortedDictionary<int, int>();
        foreach (var n in notes)
            foreach (var p in curve(n)) if (p.Key < n.Length) points[(n.Start + p.Key) / 5 * 5] = p.Value;
        if (points.Count == 0) return "";
        foreach (var x in points.Keys.ToList())
        {
            if (x >= 30 && !points.ContainsKey(x - 30)) points.TryAdd(x - 5, 0);
            if (!points.ContainsKey(x + 30)) points.TryAdd(x + 30, 0);
        }
        return $"  - xs: [{string.Join(", ", points.Keys)}]\n    ys: [{string.Join(", ", points.Values)}]\n    abbr: {abbr}\n";
    }
}
