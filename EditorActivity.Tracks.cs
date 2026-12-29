using System;
using System.Linq;
using Android.App;
using Android.OS;

namespace MXUtau;

// Duplicar/excluir faixa e aviso de alterações não salvas.
public partial class EditorActivity
{
    string saved;
    bool exitAfterSave;

    class Back : Java.Lang.Object, Android.Window.IOnBackInvokedCallback
    {
        readonly Action action;
        public Back(Action a) => action = a;
        public void OnBackInvoked() => action();
    }

    void WatchChanges()
    {
        saved = Project.Current.ToUstx();
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
            OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(0, new Back(Leave));
    }

#pragma warning disable CS0672, CA1422
    public override void OnBackPressed() => Leave();
#pragma warning restore CS0672, CA1422

    void Leave()
    {
        if (Project.Current.ToUstx() == saved) { Finish(); return; }
        new AlertDialog.Builder(this).SetTitle("Salvar alterações?")
            .SetPositiveButton("Salvar e sair", (s, e) => { exitAfterSave = true; Save(); })
            .SetNegativeButton("Descartar", (s, e) => Finish())
            .SetNeutralButton("Cancelar", (s, e) => { }).Show();
    }

    void DuplicateTrack()
    {
        var p = Project.Current;
        int i = p.Track;
        p.MixOf(p.Tracks.Count - 1);
        p.Tracks.Insert(i + 1, p.Tracks[i].Select(n => n.Clone()).ToList());
        p.Mix.Insert(i + 1, p.Mix[i].Copy());
        roll.SwitchTrack(i + 1);
        roll.Invalidate();
    }

    void DeleteTrack()
    {
        var p = Project.Current;
        if (p.Tracks.Count < 2) { Say("O projeto precisa ter pelo menos uma faixa."); return; }
        new AlertDialog.Builder(this).SetTitle("Excluir faixa?").SetMessage($"{p.Notes.Count} nota(s) serão removidas. Não dá para desfazer.")
            .SetPositiveButton("Excluir", (s, e) =>
            {
                int i = p.Track;
                p.MixOf(p.Tracks.Count - 1);
                p.Tracks.RemoveAt(i);
                p.Mix.RemoveAt(i);
                roll.SwitchTrack(Math.Min(i, p.Tracks.Count - 1));
                roll.Invalidate();
            })
            .SetNegativeButton("Cancelar", (s, e) => { }).Show();
    }
}
