using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MXUtau;

public class Note { public int Start, Length, Tone, Volume = 100, Velocity = 100, VibLength, VibDepth = 25, VibPeriod = 175, VibIn = 10, VibOut = 10; public double Preutter = double.NaN, Overlap = double.NaN; /* NaN = usa o oto */ public string Lyric = "a"; public Dictionary<int, int> Bend = new(), Dyn = new(); // Dyn: décimos de dB, passo de 30
    public List<PitchPoint> Points = new(); public bool SnapFirst = true;
    public Note Clone() { var n = (Note)MemberwiseClone(); n.Bend = new(Bend); n.Dyn = new(Dyn); n.Points = Points.Select(p => p.Copy()).ToList(); return n; } }

// x em ms a partir do início da nota; y em décimos de semitom; forma io, l, i ou o.
public class PitchPoint { public double X, Y; public string Shape = "io"; public PitchPoint Copy() => (PitchPoint)MemberwiseClone(); }

// Volume em dB, pan de -100 (esquerda) a 100 (direita).
public class TrackMix { public double Volume, Pan; public bool Mute, Solo; public string Name = ""; public TrackMix Copy() => (TrackMix)MemberwiseClone(); }

public partial class Project
{
    public double Bpm = 120;
    public List<List<Note>> Tracks = new() { new() };
    public int Track;
    public string Name = "MXUtau";
    public int BeatsPerBar = 4, BeatUnit = 4;
    public int BeatTicks => 1920 / BeatUnit;
    public int BarTicks => BeatTicks * BeatsPerBar;
    public string Backing; // WAV de acompanhamento (não vai para o .ustx)
    public List<TrackMix> Mix = new();
    public TrackMix MixOf(int i) { while (Mix.Count <= i) Mix.Add(new()); return Mix[i]; }
    public List<Note> Notes { get => Tracks[Track]; set => Tracks[Track] = value; }
    public static Project Current = new();

    public static Project ParseUst(byte[] data)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        string text;
        try { text = new UTF8Encoding(false, true).GetString(data); }
        catch (DecoderFallbackException) { text = Encoding.GetEncoding(932).GetString(data); }
        if (!text.Contains("[#")) throw new FormatException("Não é um arquivo .ust");
        var p = new Project(); Note n = null; int tick = 0;
        void Flush()
        {
            if (n == null) return;
            n.Start = tick; tick += n.Length;
            if (n.Lyric != "R" && n.Length > 0) p.Notes.Add(n);
            n = null;
        }
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("[#"))
            {
                Flush();
                if (line.Length > 2 && char.IsDigit(line[2])) n = new Note { Tone = 60 };
                continue;
            }
            var kv = line.Split('=', 2);
            if (kv.Length < 2) continue;
            if (kv[0] == "Tempo" && n == null && double.TryParse(kv[1].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var t) && t > 0) p.Bpm = t;
            if (n == null) continue;
            if (kv[0] == "Length" && int.TryParse(kv[1], out var l)) n.Length = l;
            if (kv[0] == "NoteNum" && int.TryParse(kv[1], out var num)) n.Tone = num;
            if (kv[0] == "Lyric") n.Lyric = kv[1];
            if (kv[0] is "PreUtterance" or "VoiceOverlap" && double.TryParse(kv[1].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var ms))
            { if (kv[0] == "PreUtterance") n.Preutter = ms; else n.Overlap = ms; }
        }
        Flush();
        return p;
    }

    public string ToUst()
    {
        var s = new StringBuilder($"[#SETTING]\r\nTempo={Bpm.ToString(CultureInfo.InvariantCulture)}\r\nCharset=UTF-8\r\n");
        int tick = 0, i = 0;
        void Add(int len, string lyric, int tone) => s.Append($"[#{i++:D4}]\r\nLength={len}\r\nLyric={lyric}\r\nNoteNum={tone}\r\n");
        foreach (var n in Notes.OrderBy(x => x.Start))
        {
            if (n.Start > tick) Add(n.Start - tick, "R", 60);
            int start = Math.Max(n.Start, tick), len = n.Start + n.Length - start;
            if (len <= 0) continue;
            Add(len, n.Lyric, n.Tone); tick = start + len;
        }
        return s.Append("[#TRACKEND]\r\n").ToString();
    }
}
