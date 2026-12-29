using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MXUtau;

public partial class Project
{
    public static Project Parse(byte[] data)
    {
        var text = Encoding.UTF8.GetString(data).TrimStart('\uFEFF');
        return text.Contains("voice_parts:") ? ParseUstx(text) : ParseUst(data);
    }

    static string Unquote(string v)
    {
        if (v.Length > 1 && v[0] == '\'' && v[^1] == '\'') return v[1..^1].Replace("''", "'");
        if (v.Length > 1 && v[0] == '"' && v[^1] == '"') return v[1..^1].Replace("\\\"", "\"");
        return v;
    }

    static Project ParseUstx(string text)
    {
        var p = new Project();
        var part = new List<Note>();
        var tracks = new SortedDictionary<int, List<Note>>();
        Note note = null;
        var mixes = new List<TrackMix>();
        string section = "";
        int offset = 0, trackNo = 0;
        bool inNotes = false, tempoRead = false;

        void Vibrato(string name, string text)
        {
            if (note == null || !double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)) return;
            if (name == "length") note.VibLength = Math.Clamp((int)x, 0, 100);
            if (name == "depth") note.VibDepth = Math.Clamp((int)x, 0, 200);
            if (name == "in") note.VibIn = Math.Clamp((int)x, 0, 100);
            if (name == "out") note.VibOut = Math.Clamp((int)x, 0, 100);
            if (name == "period") note.VibPeriod = Math.Clamp((int)x, 50, 500);
        }
        bool inVibrato = false, inPitch = false;
        PitchPoint point = null;
        void PointField(string field)
        {
            var pair = field.Split(':', 2);
            if (point == null || pair.Length < 2) return;
            var name = pair[0].Trim(); var v = pair[1].Trim();
            if (name == "shape") point.Shape = v;
            else if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
            { if (name == "x") point.X = d; if (name == "y") point.Y = d; }
        }

        bool inCurves = false;
        List<int> xs = new(), ys = new(), current = null, pitchX = new(), pitchY = new(), dynX = new(), dynY = new();
        string abbr = "";

        void EndCurve()
        {
            if (abbr == "pitd") { pitchX = xs; pitchY = ys; }
            if (abbr == "dyn") { dynX = xs; dynY = ys; }
            xs = new(); ys = new(); current = null; abbr = "";
        }

        void EndPart()
        {
            EndCurve();
            if (part.Count > 0)
            {
                Pitch.Import(part, pitchX, pitchY, n => n.Bend);
                Pitch.Import(part, dynX, dynY, n => n.Dyn);
                if (!tracks.TryGetValue(trackNo, out var list)) tracks[trackNo] = list = new();
                foreach (var n in part) { n.Start += offset; list.Add(n); }
            }
            part.Clear(); pitchX = new(); pitchY = new(); dynX = new(); dynY = new(); inCurves = false; note = null; offset = 0; trackNo = 0; inNotes = false;
        }

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0) continue;
            int indent = line.Length - line.TrimStart(' ').Length;
            var body = line.TrimStart(' ');
            bool item = body.StartsWith("- ");
            if (item) body = body[2..];
            var kv = body.Split(':', 2);
            var key = kv[0];
            var value = kv.Length > 1 ? Unquote(kv[1].Trim()) : "";
            int.TryParse(value, out var num);

            if (indent == 0 && !item)
            {
                if (section == "voice_parts") EndPart();
                section = key;
            }
            if (section == "tempos" && key == "bpm" && !tempoRead && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var bpm) && bpm > 0)
            { p.Bpm = bpm; tempoRead = true; }
            if (indent == 0 && !item && key == "name") p.Name = value;
            if (section is "beat_per_bar" or "time_signatures" && key == "beat_per_bar" && num is > 0 and <= 32) p.BeatsPerBar = num;
            if (section is "beat_unit" or "time_signatures" && key == "beat_unit" && num is 2 or 4 or 8 or 16) p.BeatUnit = num;
            if (section == "tracks")
            {
                if (indent == 0 && item) mixes.Add(new());
                if (mixes.Count > 0 && indent <= 2)
                {
                    var m = mixes[^1];
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d);
                    if (key == "track_name") m.Name = value;
                    if (key == "volume") m.Volume = d;
                    if (key == "pan") m.Pan = d;
                    if (key == "mute") m.Mute = value == "true";
                    if (key == "solo") m.Solo = value == "true";
                }
            }
            if (indent == 0 && !item && key == "comment") LoadSettings(p, value);
            if (section != "voice_parts") continue;

            if (indent == 0 && item) EndPart();
            int level = item ? indent + 2 : indent;
            if (level == 2)
            {
                inNotes = key == "notes";
                inCurves = key == "curves";
                if (key == "position") offset = num;
                if (key == "track_no") trackNo = num;
            }
            else if (inCurves)
            {
                if (item && indent == 2) EndCurve();
                if (key == "abbr") abbr = value;
                if (key == "xs" || key == "ys")
                {
                    current = key == "xs" ? xs : ys;
                    foreach (var field in value.Trim('[', ']').Split(','))
                        if (int.TryParse(field.Trim(), out var v)) current.Add(v);
                }
                else if (item && current != null && int.TryParse(body, out var single)) current.Add(single);
            }
            else if (inNotes && indent == 2 && item)
            {
                note = new Note { Tone = 60 };
                part.Add(note);
                if (key == "position") note.Start = num;
            }
            else if (inNotes && indent == 4 && item && note != null && (line.Contains("abbr: vol,") || line.Contains("abbr: vel,")))
            {
                var v = line.Split("value:")[^1].Trim(' ', '}');
                if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var vol)) { if (line.Contains("abbr: vel,")) note.Velocity = Math.Clamp((int)vol, 0, 200); else note.Volume = Math.Clamp((int)vol, 0, 200); }
            }
            else if (inNotes && indent == 4 && !item && note != null)
            {
                if (key == "duration") note.Length = num;
                if (key == "tone") note.Tone = num;
                if (key == "lyric") note.Lyric = value;
                inVibrato = key == "vibrato";
                inPitch = key == "pitch"; point = null;
                if (inVibrato)
                    foreach (var field in value.Trim('{', '}').Split(','))
                    {
                        var pair = field.Split(':', 2);
                        if (pair.Length == 2) Vibrato(pair[0].Trim(), pair[1]);
                    }
            }
            else if (inNotes && inPitch && note != null && indent >= 6)
            {
                if (item) { note.Points.Add(point = new PitchPoint()); foreach (var f in body.Trim('{', '}').Split(',')) PointField(f); }
                else if (key == "snap_first") note.SnapFirst = value != "false";
                else PointField(body);
            }
            else if (inNotes && inVibrato && indent == 6 && !item)
            {
                Vibrato(key, value);
            }
        }
        if (section == "voice_parts") EndPart();
        if (tracks.Count == 0) throw new FormatException("Nenhuma nota encontrada no .ustx");
        p.Tracks = tracks.Values.ToList();
        p.Mix = tracks.Keys.Select(k => k >= 0 && k < mixes.Count ? mixes[k] : new()).ToList();
        return p;
    }

    static string PitchYaml(Note n)
    {
        var points = n.Points.Count > 0 ? n.Points : new() { new() { X = -40 }, new() { X = 40 } };
        var s = new StringBuilder("    pitch:\n      data:\n");
        foreach (var p in points) s.Append(FormattableString.Invariant($"      - {{x: {p.X}, y: {p.Y}, shape: {p.Shape}}}\n"));
        return s.Append($"      snap_first: {(n.SnapFirst ? "true" : "false")}\n").ToString();
    }

    public string ToUstx()
    {
        var bpm = Bpm.ToString(CultureInfo.InvariantCulture);
        var s = new StringBuilder($"name: '{Name.Replace("'", "''")}'\ncomment: '{CommentWithSettings()}'\noutput_dir: Vocal\ncache_dir: UCache\nustx_version: '0.6'\nresolution: 480\nbpm: {bpm}\nbeat_per_bar: {BeatsPerBar}\nbeat_unit: {BeatUnit}\nexpressions: {{}}\ntime_signatures:\n- bar_position: 0\n  beat_per_bar: {BeatsPerBar}\n  beat_unit: {BeatUnit}\ntempos:\n- position: 0\n  bpm: {bpm}\ntracks:\n");
        for (int i = 0; i < Tracks.Count; i++)
        {
            var m = MixOf(i);
            var trackName = m.Name.Replace("\n", " ").Replace("'", "''");
            s.Append(FormattableString.Invariant($"- phonemizer: OpenUtau.Core.DefaultPhonemizer\n  track_name: '{trackName}'\n  volume: {m.Volume}\n  pan: {m.Pan}\n  mute: {(m.Mute ? "true" : "false")}\n  solo: {(m.Solo ? "true" : "false")}\n"));
        }
        s.Append("voice_parts:\n");
        for (int i = 0; i < Tracks.Count; i++)
        {
            var notes = Tracks[i];
            int end = notes.Count == 0 ? 1920 : notes.Max(n => n.Start + n.Length);
            s.Append($"- duration: {end}\n  name: Parte {i + 1}\n  comment: ''\n  track_no: {i}\n  position: 0\n  notes:{(notes.Count == 0 ? " []" : "")}\n");
            foreach (var n in notes.OrderBy(x => x.Start))
                s.Append($"  - position: {n.Start}\n    duration: {n.Length}\n    tone: {n.Tone}\n    lyric: '{n.Lyric.Replace("'", "''")}'\n    phoneme_expressions:\n    - {{index: 0, abbr: vol, value: {n.Volume}}}\n    - {{index: 0, abbr: vel, value: {n.Velocity}}}\n{PitchYaml(n)}    vibrato: {{length: {n.VibLength}, period: {n.VibPeriod}, depth: {n.VibDepth}, in: {n.VibIn}, out: {n.VibOut}, shift: 0, drift: 0, vol_link: 0}}\n");
            s.Append(Pitch.Export(notes));
        }
        return s.Append("wave_parts: []\n").ToString();
    }
}
