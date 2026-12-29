using System;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Media;
using Android.Widget;

namespace MXUtau;

public partial class EditorActivity
{
    AudioTrack track;
    bool busy;
    int playId;
    string VoiceDir => System.IO.Path.Combine(FilesDir.AbsolutePath, "voz");

    void Say(string s) => Toast.MakeText(this, s, ToastLength.Long).Show();

    void PickVoice()
    {
        var i = new Intent(Intent.ActionOpenDocument);
        i.AddCategory(Intent.CategoryOpenable); i.SetType("*/*");
        StartActivityForResult(i, 2);
    }

    protected override void OnActivityResult(int request, Result result, Intent data)
    {
        base.OnActivityResult(request, result, data);
        if (request == 3 && result == Result.Ok && data?.Data != null)
        {
            try
            {
                using var output = ContentResolver.OpenOutputStream(data.Data, "wt");
                var ustx = Project.Current.ToUstx();
                var bytes = System.Text.Encoding.UTF8.GetBytes(ustx);
                output.Write(bytes, 0, bytes.Length);
                output.Flush();
                saved = ustx;
                Say("Projeto salvo");
                if (exitAfterSave) Finish();
            }
            catch (Exception e) { Say("Falha ao salvar: " + e.Message); }
            return;
        }
        if (request == 3) exitAfterSave = false;
        if (request == 2 && result == Result.Ok && data?.Data != null)
            Import(() => ContentResolver.OpenInputStream(data.Data));
    }

    async void Import(Func<System.IO.Stream> open)
    {
        if (busy) return;
        busy = true; Say("Importando voz…");
        try
        {
            var dir = VoiceDir;
            await Task.Run(() => { using var s = open(); Synth.Install(s, dir); });
            Say($"Voz pronta: {Synth.Bank.Count} aliases");
        }
        catch (Exception e) { Say("Falha ao importar: " + e.Message); }
        busy = false;
    }

    void StopAudio() { playId++; track?.Stop(); track?.Release(); track = null; }

    public void RequestWave() => Run(false, true);

    async void Run(bool export, bool waveOnly = false)
    {
        if (busy) return;
        StopAudio();
        int id = playId;
        busy = true;
        var progress = new ProgressBar(this, null, Android.Resource.Attribute.ProgressBarStyleHorizontal) { Max = 100 };
        progress.SetPadding(40, 20, 40, 0);
        Synth.Cancel = false;
        Synth.Progress = f => RunOnUiThread(() => progress.Progress = (int)(f * 100));
        var dialog = new AlertDialog.Builder(this).SetTitle("Renderizando…").SetView(progress).SetCancelable(false)
            .SetNegativeButton("Cancelar", (s, e) => Synth.Cancel = true).Show();
        try
        {
            var dir = VoiceDir;
            var copy = new Project { Bpm = Project.Current.Bpm, Tracks = Project.Current.Tracks.ConvertAll(t => t.ConvertAll(n => n.Clone())), Mix = Project.Current.Mix.ConvertAll(m => m.Copy()), Backing = Project.Current.Backing };
            int missing = 0;
            var waves = new System.Collections.Generic.List<TrackWave>();
            var pcm = await Task.Run(() => { if (Synth.Bank.Count == 0) Synth.Load(dir); return Synth.Render(copy, out missing, (t, part) => waves.Add(TrackWave.From(t, part))); });
            if (Synth.Bank.Count == 0) Say("Importe uma voz (.zip) primeiro");
            else if (missing > 0) Say($"{missing} nota(s) sem alias na voz");
            if (Synth.Bank.Count > 0 && export)
            {
                var path = System.IO.Path.Combine(GetExternalFilesDir(null).AbsolutePath, $"musica_{DateTime.Now:yyyyMMdd_HHmmss}.wav");
                Synth.SaveWav(path, pcm);
                Say("Exportado: " + path);
            }
            else if (Synth.Bank.Count > 0 && waveOnly && !IsDestroyed) SetWave(waves, copy.Bpm);
            else if (Synth.Bank.Count > 0 && id == playId && !IsDestroyed)
            {
                track = new AudioTrack.Builder()
                    .SetAudioFormat(new AudioFormat.Builder().SetSampleRate(Synth.Rate).SetEncoding(Android.Media.Encoding.Pcm16bit).SetChannelMask(ChannelOut.Stereo).Build())
                    .SetTransferMode(AudioTrackMode.Static)
                    .SetBufferSizeInBytes(pcm.Length * 2).Build();
                track.Write(pcm, 0, pcm.Length);
                track.Play();
                SetWave(waves, copy.Bpm);
                double spt = 60.0 / copy.Bpm / 480 * Synth.Rate;
                roll.Playhead = () => track != null && track.PlaybackHeadPosition < pcm.Length / 2 ? track.PlaybackHeadPosition / spt : -1;
                roll.Invalidate();
            }
        }
        catch (System.OperationCanceledException) { Say("Renderização cancelada."); }
        catch (Exception e) { Say("Erro: " + e.Message); }
        Synth.Progress = null;
        if (!IsDestroyed) dialog.Dismiss();
        busy = false;
    }

    void SetWave(System.Collections.Generic.List<TrackWave> waves, double bpm)
    {
        roll.Waves = waves;
        roll.WaveTicks = TrackWave.Block / (60.0 / bpm / 480 * Synth.Rate);
        roll.Invalidate();
    }

    public void OpenPointMenu(Note n, int index)
    {
        string[] shapes = { "io", "l", "i", "o" };
        new AlertDialog.Builder(this).SetTitle("Ponto de pitch").SetItems(new[] { "Suave", "Linear", "Começa devagar", "Termina devagar", "Excluir ponto" }, (s, e) =>
        {
            if (index >= n.Points.Count) return;
            if (e.Which == 4 && n.Points.Count <= 2) { Say("A nota precisa de pelo menos 2 pontos"); return; }
            roll.Snapshot();
            if (e.Which == 4) n.Points.RemoveAt(index); else n.Points[index].Shape = shapes[e.Which];
            roll.Invalidate();
        }).Show();
    }

    protected override void OnStop() { StopAudio(); base.OnStop(); }
}
