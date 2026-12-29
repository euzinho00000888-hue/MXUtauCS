using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace MXUtau;

public class Oto { public string File; public double Offset, Consonant, Cutoff, Pre, Overlap; }

public static partial class Synth
{
    public const int Rate = 44100;
    public static Dictionary<string, Oto> Bank = new();

    static readonly Dictionary<int, (string Pre, string Suf)> PrefixMap = new();

    static void LoadPrefixMap(string dir)
    {
        PrefixMap.Clear();
        var file = Directory.EnumerateFiles(dir, "prefix.map", SearchOption.AllDirectories).OrderBy(f => f.Length).FirstOrDefault();
        if (file == null) return;
        string[] names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        foreach (var line in Sjis.GetString(File.ReadAllBytes(file)).Split('\n'))
        {
            var c = line.TrimEnd('\r').Split('\t');
            if (c.Length < 3 || c[0].Length < 2) continue;
            int key = Array.IndexOf(names, c[0][..^1]);
            if (key >= 0 && char.IsDigit(c[0][^1])) PrefixMap[(c[0][^1] - '0' + 1) * 12 + key] = (c[1], c[2]);
        }
    }

    static Encoding Sjis { get { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); return Encoding.GetEncoding(932); } }

    public static void Install(Stream zip, string dir)
    {
        var tmp = dir + ".tmp";
        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        Directory.CreateDirectory(tmp);
        using (var z = new ZipArchive(zip, ZipArchiveMode.Read, false, Sjis))
            foreach (var e in z.Entries.Where(e => e.Name != ""))
            {
                var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(tmp, e.FullName.Replace('\\', '/')));
                if (!path.StartsWith(System.IO.Path.GetFullPath(tmp) + "/")) continue;
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                e.ExtractToFile(path, true);
            }
        bool HasOto() => Directory.EnumerateFiles(tmp, "oto.ini", SearchOption.AllDirectories).Any();
        if (!HasOto()) GenerateOto(tmp);
        if (!HasOto()) throw new InvalidDataException("O zip não tem WAV utilizável");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.Move(tmp, dir);
        Load(dir);
    }

    public static void Load(string dir)
    {
        Bank = new();
        PrefixMap.Clear();
        if (!Directory.Exists(dir)) return;
        LoadPrefixMap(dir);
        foreach (var ini in Directory.EnumerateFiles(dir, "oto.ini", SearchOption.AllDirectories))
        {
            var bytes = File.ReadAllBytes(ini);
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException) { text = Sjis.GetString(bytes); }
            foreach (var line in text.Split('\n'))
            {
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                var f = line.Substring(eq + 1).Trim().Split(',');
                if (f.Length < 6) continue;
                double D(int i) => double.TryParse(f[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
                var wav = line.Substring(0, eq).TrimStart('\uFEFF');
                var alias = f[0] == "" ? System.IO.Path.GetFileNameWithoutExtension(wav) : f[0];
                Bank.TryAdd(alias, new Oto { File = FindFile(System.IO.Path.GetDirectoryName(ini), wav), Offset = D(1), Consonant = D(2), Cutoff = D(3), Pre = D(4), Overlap = D(5) });
            }
        }
    }

    static string FindFile(string dir, string name)
    {
        var path = System.IO.Path.Combine(dir, name.Replace('\\', '/').Trim());
        if (File.Exists(path)) return path;
        var parent = System.IO.Path.GetDirectoryName(path);
        if (!Directory.Exists(parent)) return path;
        return Directory.EnumerateFiles(parent).FirstOrDefault(f => f.Equals(path, StringComparison.OrdinalIgnoreCase)) ?? path;
    }

    internal static string Vowel(string lyric)
    {
        if (string.IsNullOrEmpty(lyric)) return "-";
        char c = lyric[^1];
        if ("aiueon".Contains(c)) return c.ToString();
        if (c >= 'ァ' && c <= 'ヶ') c = (char)(c - 0x60);
        string[] rows = { "ぁあかがさざただなはばぱまゃやらゎわ", "ぃいきぎしじちぢにひびぴみり", "ぅうくぐすずつづぬふぶぷむゅゆるゔ", "ぇえけげせぜてでねへべぺめれ", "ぉおこごそぞとどのほぼぽもょよろを", "ん" };
        for (int i = 0; i < rows.Length; i++) if (rows[i].Contains(c)) return "aiueon"[i].ToString();
        return "-";
    }

    static Oto Find(string lyric, string prev, int tone = 60)
    {
        if (PrefixMap.TryGetValue(tone, out var x))
            foreach (var l in Kana.Spellings(lyric))
                foreach (var a in new[] { $"{prev} {l}", l, $"- {l}", $"* {l}" })
                    if (Bank.TryGetValue(x.Pre + a + x.Suf, out var mapped)) return mapped;
        foreach (var l in Kana.Spellings(lyric))
            foreach (var a in new[] { $"{prev} {l}", l, $"- {l}", $"* {l}" })
                if (Bank.TryGetValue(a, out var o)) return o;
        return null;
    }

    static float[] ReadWav(string path)
    {
        using var r = new BinaryReader(File.OpenRead(path));
        r.ReadBytes(12);
        int ch = 1, rate = Rate, bits = 16;
        bool isFloat = false;
        while (r.BaseStream.Position + 8 <= r.BaseStream.Length)
        {
            var id = new string(r.ReadChars(4));
            int size = r.ReadInt32();
            if (id == "data")
            {
                var d = r.ReadBytes(size);
                int step = bits / 8, frame = step * ch;
                var src = new float[d.Length / frame];
                for (int i = 0; i < src.Length; i++)
                {
                    int p = i * frame;
                    src[i] = isFloat ? BitConverter.ToSingle(d, p) : step == 1 ? (d[p] - 128) / 128f : (short)(d[p + step - 2] | d[p + step - 1] << 8) / 32768f;
                }
                if (rate == Rate) return src;
                var res = new float[(int)((long)src.Length * Rate / rate)];
                for (int i = 0; i < res.Length; i++) res[i] = At(src, (double)i * rate / Rate);
                return res;
            }
            var chunk = r.ReadBytes(size + (size & 1));
            if (id == "fmt ") { ch = BitConverter.ToInt16(chunk, 2); rate = BitConverter.ToInt32(chunk, 4); bits = BitConverter.ToInt16(chunk, 14); isFloat = bits == 32 && (chunk[0] == 3 || chunk.Length > 25 && chunk[24] == 3); }
        }
        throw new InvalidDataException("WAV sem dados: " + path);
    }

    static float At(float[] s, double p)
    {
        int i = (int)Math.Floor(p);
        if (i < 0 || i + 1 >= s.Length) return 0;
        return s[i] + (s[i + 1] - s[i]) * (float)(p - i);
    }

    public static short[] Render(Project project, out int missing, Action<int, float[]> onTrack = null)
    {
        missing = 0;
        var sum = new float[Rate * 2]; // estéreo intercalado
        bool solo = Enumerable.Range(0, project.Tracks.Count).Any(i => project.MixOf(i).Solo);
        for (int t = 0; t < project.Tracks.Count; t++)
        {
            var m = project.MixOf(t);
            if (solo ? !m.Solo : m.Mute) continue;
            Humanizer.Track = t;
            var part = RenderTrack(project, project.Tracks[t], ref missing);
            onTrack?.Invoke(t, part);
            if (part.Length * 2 > sum.Length) Array.Resize(ref sum, part.Length * 2);
            double gain = Math.Pow(10, m.Volume / 20) * 1.414, angle = (Math.Clamp(m.Pan / 100, -1, 1) + 1) * Math.PI / 4;
            float left = (float)(Math.Cos(angle) * gain), right = (float)(Math.Sin(angle) * gain);
            for (int i = 0; i < part.Length; i++) { sum[2 * i] += part[i] * left; sum[2 * i + 1] += part[i] * right; }
        }
        if (File.Exists(project.Backing))
        {
            var music = ReadWav(project.Backing);
            if (music.Length * 2 > sum.Length) Array.Resize(ref sum, music.Length * 2);
            for (int i = 0; i < music.Length; i++) { sum[2 * i] += music[i] * 0.8f; sum[2 * i + 1] += music[i] * 0.8f; }
        }
        float peak = Math.Max(1, sum.Max(v => Math.Abs(v)));
        return sum.Select(v => (short)(v / peak * 32000)).ToArray();
    }

    public static void SaveWav(string path, short[] pcm)
    {
        using var w = new BinaryWriter(File.Create(path));
        void Tag(string s) => w.Write(Encoding.ASCII.GetBytes(s));
        Tag("RIFF"); w.Write(36 + pcm.Length * 2); Tag("WAVEfmt "); w.Write(16);
        w.Write((short)1); w.Write((short)2); w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)16);
        Tag("data"); w.Write(pcm.Length * 2);
        foreach (var s in pcm) w.Write(s);
    }
}
