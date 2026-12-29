using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace MXUtau;

// Ajustes guardados no comentário do .ustx, no mesmo formato do app Java:
// [mxutau r=ativo,intensidade,flutuação,tremor,vibrato,entrada,volume,tempo,variação;b=ativo,volume,pausa,duração,brilho,início,banco]
public partial class Project
{
    public string Comment = "";
    static readonly Regex Tag = new(@"\s*\[mxutau r=([0-9,\-]*);b=([0-9,]*)\]");

    static void LoadSettings(Project p, string comment)
    {
        p.Comment = Tag.Replace(comment, "").Trim();
        var m = Tag.Match(comment);
        if (!m.Success) return;
        int[] Numbers(string s) => s.Split(',').Select(x => int.TryParse(x, out var v) ? v : 0).ToArray();
        int Pct(int v) => Math.Clamp(v, 0, 100);
        var r = Numbers(m.Groups[1].Value);
        if (r.Length >= 9)
        {
            Humanizer.On = r[0] != 0; Humanizer.Amount = Pct(r[1]); Humanizer.Drift = Pct(r[2]); Humanizer.Jitter = Pct(r[3]);
            Humanizer.Vibrato = Pct(r[4]); Humanizer.Attack = Pct(r[5]); Humanizer.Dynamics = Pct(r[6]);
            Humanizer.Timing = Math.Clamp(r[7], 0, 30); Humanizer.Seed = r[8];
        }
        var b = Numbers(m.Groups[2].Value);
        if (b.Length >= 7)
        {
            Synth.Breathe = b[0] != 0; Synth.BreathLevel = Pct(b[1]); Synth.BreathMinGap = Math.Clamp(b[2], 150, 3000);
            Synth.BreathMaxLen = Math.Clamp(b[3], 120, 900); Synth.BreathBright = Pct(b[4]);
            Synth.BreathAtStart = b[5] == 1; Synth.BreathUseBank = b[6] != 0;
        }
    }

    string CommentWithSettings()
    {
        static int B(bool v) => v ? 1 : 0;
        var tag = $"[mxutau r={B(Humanizer.On)},{Humanizer.Amount},{Humanizer.Drift},{Humanizer.Jitter},{Humanizer.Vibrato},{Humanizer.Attack},{Humanizer.Dynamics},{Humanizer.Timing},{Humanizer.Seed};"
            + $"b={B(Synth.Breathe)},{Synth.BreathLevel},{Synth.BreathMinGap},{Synth.BreathMaxLen},{Synth.BreathBright},{B(Synth.BreathAtStart)},{B(Synth.BreathUseBank)}]";
        return (Comment.Replace('\n', ' ') + " " + tag).Trim().Replace("'", "''");
    }
}
