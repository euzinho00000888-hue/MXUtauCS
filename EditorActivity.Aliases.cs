using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Android.App;
using Android.Media;
using Android.Widget;

namespace MXUtau;

// Navegador de aliases (toque para ouvir) e prefixo/sufixo do gerador de oto.
public partial class EditorActivity
{
    void AliasBrowser()
    {
        if (Synth.Bank.Count == 0 && System.IO.Directory.Exists(VoiceDir)) Synth.Load(VoiceDir);
        if (Synth.Bank.Count == 0) { Say("Importe uma voz (.zip) primeiro"); return; }
        var all = Synth.Bank.Keys.OrderBy(a => a, StringComparer.Ordinal).ToList();
        var search = new EditText(this) { Hint = "Filtrar aliases…" };
        search.SetSingleLine(true);
        var list = new ListView(this);
        var shown = all;
        void Fill()
        {
            shown = all.Where(a => a.Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            list.Adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleListItem1, shown);
        }
        search.TextChanged += (s, e) => Fill();
        list.ItemClick += (s, e) => Hear(shown[e.Position]);
        var box = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
        box.AddView(search);
        box.AddView(list);
        Fill();
        var dialog = new AlertDialog.Builder(this).SetTitle($"{all.Count} aliases").SetView(box)
            .SetPositiveButton("Fechar", (s, e) => { }).Create();
        dialog.DismissEvent += (s, e) => StopAudio();
        dialog.Show();
    }

    async void Hear(string alias)
    {
        if (busy) return;
        StopAudio();
        int id = playId;
        busy = true;
        Synth.Cancel = false;
        try
        {
            var test = new Project();
            test.Notes.Add(new Note { Length = 480, Tone = 60, Lyric = alias });
            var pcm = await Task.Run(() => Synth.Render(test, out _));
            if (id == playId && !IsDestroyed)
            {
                track = new AudioTrack.Builder()
                    .SetAudioFormat(new AudioFormat.Builder().SetSampleRate(Synth.Rate).SetEncoding(Android.Media.Encoding.Pcm16bit).SetChannelMask(ChannelOut.Stereo).Build())
                    .SetTransferMode(AudioTrackMode.Static)
                    .SetBufferSizeInBytes(pcm.Length * 2).Build();
                track.Write(pcm, 0, pcm.Length);
                track.Play();
            }
        }
        catch (Exception e) { Say("Erro: " + e.Message); }
        busy = false;
    }

    void OtoDialog()
    {
        if (!System.IO.Directory.Exists(VoiceDir)) { Say("Importe uma voz (.zip) primeiro"); return; }
        var prefix = new EditText(this) { Hint = "Prefixo do alias (opcional)", Text = Synth.OtoPrefix };
        var suffix = new EditText(this) { Hint = "Sufixo do alias (opcional)", Text = Synth.OtoSuffix };
        var box = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
        box.AddView(prefix);
        box.AddView(suffix);
        var vcv = new CheckBox(this) { Text = "Detectar VCV pelo nome (a ka)", Checked = Synth.OtoVcv };
        box.AddView(vcv);
        new AlertDialog.Builder(this).SetTitle("Gerar oto.ini").SetView(box)
            .SetPositiveButton("Continuar", (s, e) =>
            {
                Synth.OtoPrefix = prefix.Text.Replace(",", "").Replace("=", "");
                Synth.OtoSuffix = suffix.Text.Replace(",", "").Replace("=", "");
                Synth.OtoVcv = vcv.Checked;
                OtoChoose();
            })
            .SetNegativeButton("Cancelar", (s, e) => { }).Show();
    }
}
