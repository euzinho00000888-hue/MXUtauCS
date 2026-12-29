using System.Collections.Generic;
using System.Linq;

namespace MXUtau;

// Porte de Kana.java: hiragana, katakana e romaji na busca de aliases.
public static class Kana
{
    static readonly string[] T = {
        "きゃ","kya","きゅ","kyu","きょ","kyo","しゃ","sha","しゅ","shu","しょ","sho","ちゃ","cha","ちゅ","chu","ちょ","cho",
        "にゃ","nya","にゅ","nyu","にょ","nyo","ひゃ","hya","ひゅ","hyu","ひょ","hyo","みゃ","mya","みゅ","myu","みょ","myo",
        "りゃ","rya","りゅ","ryu","りょ","ryo","ぎゃ","gya","ぎゅ","gyu","ぎょ","gyo","じゃ","ja","じゅ","ju","じょ","jo",
        "びゃ","bya","びゅ","byu","びょ","byo","ぴゃ","pya","ぴゅ","pyu","ぴょ","pyo",
        "あ","a","い","i","う","u","え","e","お","o",
        "か","ka","き","ki","く","ku","け","ke","こ","ko",
        "さ","sa","し","shi","す","su","せ","se","そ","so",
        "た","ta","ち","chi","つ","tsu","て","te","と","to",
        "な","na","に","ni","ぬ","nu","ね","ne","の","no",
        "は","ha","ひ","hi","ふ","fu","へ","he","ほ","ho",
        "ま","ma","み","mi","む","mu","め","me","も","mo",
        "や","ya","ゆ","yu","よ","yo",
        "ら","ra","り","ri","る","ru","れ","re","ろ","ro",
        "わ","wa","を","wo","ん","n",
        "が","ga","ぎ","gi","ぐ","gu","げ","ge","ご","go",
        "ざ","za","じ","ji","ず","zu","ぜ","ze","ぞ","zo",
        "だ","da","ぢ","di","づ","du","で","de","ど","do",
        "ば","ba","び","bi","ぶ","bu","べ","be","ぼ","bo",
        "ぱ","pa","ぴ","pi","ぷ","pu","ぺ","pe","ぽ","po",
        "ゔ","vu"
    };
    static readonly string[] Extra = { "si","し", "ti","ち", "tu","つ", "hu","ふ", "zi","じ", "tya","ちゃ", "tyu","ちゅ", "tyo","ちょ", "sya","しゃ", "syu","しゅ", "syo","しょ", "zya","じゃ", "zyu","じゅ", "zyo","じょ", "jya","じゃ", "jyu","じゅ", "jyo","じょ", "nn","ん", "m","ん" };
    static readonly Dictionary<string, string> H2R = new(), R2H = new();

    static Kana()
    {
        for (int i = 0; i < T.Length; i += 2) { H2R[T[i]] = T[i + 1]; R2H.TryAdd(T[i + 1], T[i]); }
        for (int i = 0; i < Extra.Length; i += 2) R2H[Extra[i]] = Extra[i + 1];
    }

    static string Hira(string s) => new(s.Select(c => c >= 'ァ' && c <= 'ヶ' ? (char)(c - 0x60) : c).ToArray());

    static string Romaji(string s)
    {
        var result = "";
        for (int i = 0; i < s.Length;)
        {
            if (i + 1 < s.Length && H2R.TryGetValue(s.Substring(i, 2), out var two)) { result += two; i += 2; continue; }
            if (H2R.TryGetValue(s.Substring(i, 1), out var one)) result += one;
            else if (s[i] != 'ー' && s[i] != 'っ') return null;
            i++;
        }
        return result;
    }

    // Troca kana por romaji e vice-versa; mantém o que não reconhecer (inclusive "a ka").
    public static string Toggle(string lyric)
    {
        bool toRomaji = lyric.Any(c => c >= 0x3041 && c <= 0x30FF);
        return string.Join(' ', lyric.Split(' ').Select(t =>
            toRomaji ? Romaji(Hira(t)) is { Length: > 0 } r ? r : t
                     : R2H.TryGetValue(t.ToLowerInvariant(), out var k) ? k : t));
    }

    // A letra como foi escrita e, depois, as grafias equivalentes.
    public static IEnumerable<string> Spellings(string lyric)
    {
        var l = (lyric ?? "").Trim();
        var low = l.ToLowerInvariant();
        var list = new List<string> { l, low };
        if (l.Any(c => c >= 0x3041 && c <= 0x30FF)) { list.Add(Hira(l)); list.Add(Romaji(Hira(l))); }
        else if (R2H.TryGetValue(low, out var kana)) list.Add(kana);
        return list.Where(x => !string.IsNullOrEmpty(x)).Distinct();
    }
}
