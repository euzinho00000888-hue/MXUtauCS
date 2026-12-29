using System;
using Android.App;
using Android.Widget;

namespace MXUtau;

public partial class EditorActivity
{
    void MixDialog()
    {
        var m = Project.Current.MixOf(Project.Current.Track);
        var box = new LinearLayout(this) { Orientation = Orientation.Vertical };
        box.SetPadding(40, 20, 40, 20);
        void Slider(string name, int value, int min, int max, Action<int> set)
        {
            var label = new TextView(this) { Text = $"{name}: {value}" };
            var bar = new SeekBar(this) { Max = max - min, Progress = value - min };
            bar.ProgressChanged += (s, e) => { set(min + e.Progress); label.Text = $"{name}: {min + e.Progress}"; };
            box.AddView(label); box.AddView(bar);
        }
        Slider("Volume (dB)", (int)m.Volume, -24, 12, v => m.Volume = v);
        Slider("Pan", (int)m.Pan, -100, 100, v => m.Pan = v);
        var mute = new CheckBox(this) { Text = "Mudo", Checked = m.Mute };
        mute.CheckedChange += (s, e) => m.Mute = e.IsChecked;
        var solo = new CheckBox(this) { Text = "Solo", Checked = m.Solo };
        solo.CheckedChange += (s, e) => m.Solo = e.IsChecked;
        box.AddView(mute); box.AddView(solo);
        new AlertDialog.Builder(this).SetTitle("Faixa " + (Project.Current.Track + 1)).SetView(box)
            .SetPositiveButton("OK", (s, e) => { }).Show();
    }

    void BreathDialog()
    {
        var box = new LinearLayout(this) { Orientation = Orientation.Vertical };
        box.SetPadding(40, 20, 40, 20);
        void Check(string name, bool value, Action<bool> set)
        {
            var c = new CheckBox(this) { Text = name, Checked = value };
            c.CheckedChange += (s, e) => set(e.IsChecked);
            box.AddView(c);
        }
        void Slider(string name, int value, int min, int max, Action<int> set)
        {
            var label = new TextView(this) { Text = $"{name}: {value}" };
            var bar = new SeekBar(this) { Max = max - min, Progress = value - min };
            bar.ProgressChanged += (s, e) => { set(min + e.Progress); label.Text = $"{name}: {min + e.Progress}"; };
            box.AddView(label); box.AddView(bar);
        }
        Check("Respiração automática", Synth.Breathe, v => Synth.Breathe = v);
        Check("Usar amostra do banco", Synth.BreathUseBank, v => Synth.BreathUseBank = v);
        Check("Também antes da primeira frase", Synth.BreathAtStart, v => Synth.BreathAtStart = v);
        Slider("Volume", Synth.BreathLevel, 0, 100, v => Synth.BreathLevel = v);
        Slider("Pausa mínima (ms)", Synth.BreathMinGap, 150, 3000, v => Synth.BreathMinGap = v);
        Slider("Duração máxima (ms)", Synth.BreathMaxLen, 120, 900, v => Synth.BreathMaxLen = v);
        Slider("Brilho", Synth.BreathBright, 0, 100, v => Synth.BreathBright = v);
        var scroll = new ScrollView(this);
        scroll.AddView(box);
        new AlertDialog.Builder(this).SetTitle("Respirações").SetView(scroll)
            .SetPositiveButton("OK", (s, e) => { }).Show();
    }

    void Realism()
    {
        var box = new LinearLayout(this) { Orientation = Orientation.Vertical };
        box.SetPadding(40, 20, 40, 20);
        var on = new CheckBox(this) { Text = "Ativado", Checked = Humanizer.On };
        on.CheckedChange += (s, e) => Humanizer.On = e.IsChecked;
        box.AddView(on);
        void Slider(string name, int value, int max, Action<int> set)
        {
            var label = new TextView(this) { Text = $"{name}: {value}" };
            var bar = new SeekBar(this) { Max = max, Progress = value };
            bar.ProgressChanged += (s, e) => { set(e.Progress); label.Text = $"{name}: {e.Progress}"; };
            box.AddView(label); box.AddView(bar);
        }
        Slider("Intensidade", Humanizer.Amount, 100, v => Humanizer.Amount = v);
        Slider("Flutuação", Humanizer.Drift, 100, v => Humanizer.Drift = v);
        Slider("Tremor", Humanizer.Jitter, 100, v => Humanizer.Jitter = v);
        Slider("Vibrato", Humanizer.Vibrato, 100, v => Humanizer.Vibrato = v);
        Slider("Entrada e queda", Humanizer.Attack, 100, v => Humanizer.Attack = v);
        Slider("Volume", Humanizer.Dynamics, 100, v => Humanizer.Dynamics = v);
        Slider("Tempo (ms)", Humanizer.Timing, 30, v => Humanizer.Timing = v);
        var scroll = new ScrollView(this);
        scroll.AddView(box);
        new AlertDialog.Builder(this).SetTitle("Voz realista").SetView(scroll)
            .SetNeutralButton("Nova variação", (s, e) => Humanizer.Seed++)
            .SetPositiveButton("OK", (s, e) => { }).Show();
    }
}
