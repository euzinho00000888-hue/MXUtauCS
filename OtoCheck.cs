using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MXUtau;

// Porte da validação de OtoGenerator.java: arquivos ausentes e valores fora do áudio.
public static partial class Synth
{
    public static List<string> ValidateOto()
    {
        var problems = new List<string>();
        var durations = new Dictionary<string, double>();
        foreach (var (alias, o) in Bank)
        {
            string why = null;
            if (!File.Exists(o.File)) why = "arquivo ausente";
            else
            {
                if (!durations.TryGetValue(o.File, out var ms))
                {
                    try { ms = ReadWav(o.File).Length * 1000.0 / Rate; } catch { ms = -1; }
                    durations[o.File] = ms;
                }
                if (ms < 0) why = "WAV ilegível";
                else if (o.Offset >= ms) why = "offset depois do fim do áudio";
                else if (o.Cutoff > 0 && ms - o.Cutoff <= o.Offset) why = "cutoff corta todo o áudio";
                else if (o.Consonant < 0 || o.Pre < 0) why = "valor negativo";
                else if (o.Consonant > 0 && o.Pre > o.Consonant + 1) why = "preutterance maior que a consoante";
            }
            if (why != null) problems.Add($"{alias} ({Path.GetFileName(o.File)}): {why}");
        }
        return problems;
    }
}
