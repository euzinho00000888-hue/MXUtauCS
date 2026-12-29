using System;
using System.Linq;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Widget;

namespace MXUtau;

[Activity(ScreenOrientation = ScreenOrientation.SensorLandscape, ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize, Theme = "@android:style/Theme.Material.NoActionBar")]
public partial class EditorActivity : Activity
{
    PianoRoll roll;

    protected override void OnCreate(Bundle state)
    {
        base.OnCreate(state);
        roll = new PianoRoll(this);
        var bar = new LinearLayout(this);
        void Btn(string t, Action a) { var b = new Button(this) { Text = t }; b.SetAllCaps(false); b.Click += (s, e) => { a(); roll.Invalidate(); }; bar.AddView(b); }
        Btn("✏ Lápis", () => { roll.Pencil = !roll.Pencil; Toast.MakeText(this, roll.Pencil ? "Lápis ligado" : "Mover/rolar", ToastLength.Short).Show(); });
        Btn("↶", roll.Undo); Btn("↷", roll.Redo); Btn("Editar", EditMenu);
        Btn("Pontos", () => { roll.EditPoints = !roll.EditPoints; roll.DrawPitch = false; Say(roll.EditPoints ? "Toque numa nota e arraste os pontos. Toque na linha cria um; toque no ponto abre as opções" : "Editar notas"); });
        Btn("PIT", () => { roll.EditPoints = false; roll.DrawPitch = !roll.DrawPitch; Toast.MakeText(this, roll.DrawPitch ? "Desenhar afinação" : "Editar notas", ToastLength.Short).Show(); });
        Btn("Batch Edits", Batch);
        Btn("Letras", () => Ask("Letras separadas por espaço", "", v =>
        {
            roll.Snapshot();
            var words = v.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var notes = Project.Current.Notes.OrderBy(n => n.Start).ToList();
            for (int i = 0; i < Math.Min(words.Length, notes.Count); i++) notes[i].Lyric = words[i];
        }));
        Btn("BPM", () => Ask("BPM", Project.Current.Bpm.ToString(), v => { if (double.TryParse(v, out var b) && b > 0) Project.Current.Bpm = b; }));
        Btn("Zoom +", () => roll.Zoom(1.25f));
        Btn("Zoom −", () => roll.Zoom(0.8f));
        Btn("▶", () => Run(false)); Btn("■", StopAudio); Btn("Voz (.zip)", () => Picker.Show(this, new[] { ".zip" }, path => Import(() => System.IO.File.OpenRead(path)), PickVoice)); Btn("WAV", () => Run(true));
        Btn("Voz realista", Realism);
        Btn("Respirar", BreathDialog);
        Btn("Faixa", () =>
        {
            var p = Project.Current;
            var items = p.Tracks.Select((t, i) => $"{(i == p.Track ? "● " : "")}{(p.MixOf(i).Name == "" ? $"Faixa {i + 1}" : p.MixOf(i).Name)} ({t.Count} notas)").Append("+ Nova faixa").Append("Volume e pan da faixa atual").Append("Duplicar faixa atual").Append("Excluir faixa atual").Append("Renomear faixa atual").ToArray();
            new AlertDialog.Builder(this).SetTitle("Faixas").SetItems(items, (s, e) =>
            {
                if (e.Which == p.Tracks.Count + 1) { MixDialog(); return; }
                if (e.Which == p.Tracks.Count + 2) { DuplicateTrack(); return; }
                if (e.Which == p.Tracks.Count + 3) { DeleteTrack(); return; }
                if (e.Which == p.Tracks.Count + 4) { Ask("Nome da faixa", p.MixOf(p.Track).Name, v => p.MixOf(p.Track).Name = v); return; }
                if (e.Which == p.Tracks.Count) p.Tracks.Add(new());
                roll.SwitchTrack(e.Which);
                roll.Invalidate();
            }).Show();
        });
        Btn("Salvar", Save);
        var top = new HorizontalScrollView(this); top.AddView(bar);
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.SetFitsSystemWindows(true);
        root.AddView(top);
        root.AddView(roll, new LinearLayout.LayoutParams(-1, 0, 1));
        SetContentView(root);
        WatchChanges();
    }

    public void Ask(string title, string value, Action<string> ok)
    {
        var edit = new EditText(this) { Text = value };
        new AlertDialog.Builder(this).SetTitle(title).SetView(edit)
            .SetPositiveButton("OK", (s, e) => { ok(edit.Text.Trim()); roll.Invalidate(); })
            .SetNegativeButton("Cancelar", (s, e) => { }).Show();
    }

    void Batch()
    {
        string[] items = { "Oitava acima", "Oitava abaixo", "Quantizar 1/16", "Juntar (legato)", "Resetar letras", "Vibrato (nota selecionada ou todas)", "Velocidade (nota selecionada ou todas)", "Letras: kana ⇄ romaji", "Validar o oto.ini da voz", "Gerar oto.ini…", "Ouvir aliases da voz" };
        new AlertDialog.Builder(this).SetTitle("Batch Edits").SetItems(items, (s, e) =>
        {
            if (e.Which == 8) { Validate(); return; }
            if (e.Which == 10) { AliasBrowser(); return; }
            if (e.Which == 9) { OtoDialog(); return; }
            if (e.Which == 6)
            {
                Ask("Velocidade (0 a 200)", (roll.SelectedNote?.Velocity ?? 100).ToString(), v =>
                {
                    if (!int.TryParse(v, out var vel)) return;
                    roll.Snapshot();
                    foreach (var n in Project.Current.Notes.Where(n => roll.SelectedNote == null || n == roll.SelectedNote)) n.Velocity = Math.Clamp(vel, 0, 200);
                });
                return;
            }
            roll.Snapshot();
            var notes = Project.Current.Notes.OrderBy(n => n.Start).ToList();
            for (int i = 0; i < notes.Count; i++)
            {
                var n = notes[i];
                if (e.Which == 0) n.Tone = Math.Min(n.Tone + 12, 107);
                if (e.Which == 1) n.Tone = Math.Max(n.Tone - 12, 24);
                if (e.Which == 2) n.Start = (n.Start + 60) / 120 * 120;
                if (e.Which == 3 && i + 1 < notes.Count && notes[i + 1].Start > n.Start) n.Length = notes[i + 1].Start - n.Start;
                if (e.Which == 4) n.Lyric = "a";
                if (e.Which == 7) n.Lyric = Kana.Toggle(n.Lyric);
                if (e.Which == 5 && (roll.SelectedNote == null || n == roll.SelectedNote)) n.VibLength = n.VibLength > 0 ? 0 : 65;
            }
            roll.Invalidate();
        }).Show();
    }

    void EditMenu()
    {
        string[] items = { "Dividir nota", "Duplicar nota", "Excluir nota", "Centralizar notas", "Limpar notas da faixa", "Transpor projeto…", "Grade…", "Trilha de acompanhamento (WAV)…", "Remover acompanhamento", "Renomear projeto…", "Fórmula de compasso…" };
        new AlertDialog.Builder(this).SetTitle("Editar").SetItems(items, (s, e) =>
        {
            if (e.Which == 0 && !roll.Split()) Say("Toque em uma nota primeiro");
            if (e.Which == 1 && !roll.Duplicate()) Say("Toque em uma nota primeiro");
            if (e.Which == 2 && !roll.DeleteSelected()) Say("Toque em uma nota primeiro");
            if (e.Which == 3) roll.Center();
            if (e.Which == 4) { roll.Snapshot(); Project.Current.Notes.Clear(); }
            if (e.Which == 5) Ask("Semitons (ex.: 2 ou -3)", "0", v =>
            {
                if (!int.TryParse(v, out var semis)) return;
                foreach (var n in Project.Current.Tracks.SelectMany(t => t)) n.Tone = Math.Clamp(n.Tone + semis, 24, 107);
            });
            if (e.Which == 7) Picker.Show(this, new[] { ".wav" }, path => { Project.Current.Backing = path; Say("Acompanhamento adicionado"); },
                () => Say("Para o acompanhamento, permita o acesso aos arquivos e use o seletor do MXUtau"));
            if (e.Which == 8) Project.Current.Backing = null;
            if (e.Which == 9) Ask("Nome do projeto", Project.Current.Name, v => { if (v != "") Project.Current.Name = v; });
            if (e.Which == 10) Ask("Compasso (ex.: 3/4 ou 6/8)", $"{Project.Current.BeatsPerBar}/{Project.Current.BeatUnit}", v =>
            {
                var f = v.Split('/');
                if (f.Length == 2 && int.TryParse(f[0], out var beats) && beats is > 0 and <= 32 && int.TryParse(f[1], out var unit) && unit is 2 or 4 or 8 or 16)
                { Project.Current.BeatsPerBar = beats; Project.Current.BeatUnit = unit; }
                else Say("Compasso inválido");
            });
            if (e.Which == 6)
            {
                int[] ticks = { 480, 240, 160, 120, 60 };
                new AlertDialog.Builder(this).SetTitle("Grade").SetItems(new[] { "1/4", "1/8", "1/8 tercina", "1/16", "1/32" }, (d, c) => roll.Grid = ticks[c.Which]).Show();
            }
            roll.Invalidate();
        }).Show();
    }

    void OtoChoose()
    {
        new AlertDialog.Builder(this).SetTitle("Alias").SetItems(new[] { "Nome do arquivo", "Hiragana", "Romaji" }, (s, kana) =>
            new AlertDialog.Builder(this).SetTitle("Gerar oto.ini")
                .SetItems(new[] { "Só adicionar o que falta", "Substituir tudo (guarda cópia .bak)" }, async (d, mode) =>
                {
                    if (busy) return;
                    busy = true; Say("Gerando oto.ini…");
                    try
                    {
                        var dir = VoiceDir;
                        int count = await System.Threading.Tasks.Task.Run(() => { var n = Synth.GenerateOto(dir, kana.Which, mode.Which == 0); Synth.Load(dir); return n; });
                        var skip = Synth.OtoSkipped;
                        new AlertDialog.Builder(this).SetTitle($"{count} linha(s) gerada(s), {skip.Count} ignorado(s)")
                            .SetMessage(skip.Count == 0 ? "Nenhum arquivo ignorado." : string.Join("\n", skip))
                            .SetPositiveButton("OK", (a, b) => { }).Show();
                    }
                    catch (Exception ex) { Say("Falha ao gerar: " + ex.Message); }
                    busy = false;
                }).Show()).Show();
    }

    void Validate()
    {
        if (Synth.Bank.Count == 0) Synth.Load(VoiceDir);
        if (Synth.Bank.Count == 0) { Say("Importe uma voz (.zip) primeiro"); return; }
        var problems = Synth.ValidateOto();
        var text = problems.Count == 0 ? "Nenhum problema encontrado." : string.Join("\n", problems.Take(40));
        new AlertDialog.Builder(this).SetTitle($"{Synth.Bank.Count} aliases, {problems.Count} problema(s)").SetMessage(text)
            .SetPositiveButton("OK", (s, e) => { }).Show();
    }

    void Save()
    {
        GetSharedPreferences("mx", FileCreationMode.Private).Edit().PutString("last", Project.Current.ToUstx()).Apply();
        var i = new Intent(Intent.ActionCreateDocument);
        i.AddCategory(Intent.CategoryOpenable); i.SetType("application/octet-stream");
        i.PutExtra(Intent.ExtraTitle, Project.Current.Name + ".ustx");
        StartActivityForResult(i, 3);
    }
}
