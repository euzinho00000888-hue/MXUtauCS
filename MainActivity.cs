using System;
using System.IO;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;

namespace MXUtau;

[Activity(Label = "MXUtau", MainLauncher = true, Theme = "@android:style/Theme.Material.Light.NoActionBar")]
public class MainActivity : Activity
{
    protected override void OnCreate(Bundle state)
    {
        base.OnCreate(state);
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.SetPadding(48, 48, 48, 48);
        root.SetFitsSystemWindows(true);
        void Title(string t) { var v = new TextView(this) { Text = t, TextSize = 20 }; v.SetPadding(0, 32, 0, 16); root.AddView(v); }
        void Card(string t, Action a) { var b = new Button(this) { Text = t }; b.SetAllCaps(false); b.Click += (s, e) => a(); root.AddView(b); }
        Title("Start");
        Card("New — criar projeto", () => Edit(new Project()));
        Card("Open — abrir .ust ou .ustx", () => Picker.Show(this, new[] { ".ust", ".ustx" }, path =>
        {
            try { Load(File.ReadAllBytes(path)); }
            catch (Exception e) { Toast.MakeText(this, e.Message, ToastLength.Long).Show(); }
        }, () =>
        {
            var i = new Intent(Intent.ActionOpenDocument);
            i.AddCategory(Intent.CategoryOpenable); i.SetType("*/*");
            StartActivityForResult(i, 1);
        }));
        Title("Recent");
        var last = GetSharedPreferences("mx", FileCreationMode.Private).GetString("last", null);
        if (last != null) Card("Último projeto salvo", () => Load(System.Text.Encoding.UTF8.GetBytes(last)));
        Title("Template");
        Card("Escala Dó maior", () =>
        {
            var p = new Project(); int t = 0;
            foreach (var tone in new[] { 60, 62, 64, 65, 67, 69, 71, 72 }) { p.Notes.Add(new Note { Start = t, Length = 480, Tone = tone }); t += 480; }
            Edit(p);
        });
        var scroll = new ScrollView(this); scroll.AddView(root);
        SetContentView(scroll);
    }

    void Edit(Project p) { Project.Current = p; StartActivity(typeof(EditorActivity)); }

    void Load(byte[] data)
    {
        try { Edit(Project.Parse(data)); }
        catch (Exception e) { Toast.MakeText(this, e.Message, ToastLength.Long).Show(); }
    }

    protected override void OnActivityResult(int request, Result result, Intent data)
    {
        base.OnActivityResult(request, result, data);
        if (result != Result.Ok || data?.Data == null) return;
        using var input = ContentResolver.OpenInputStream(data.Data);
        using var ms = new MemoryStream();
        input.CopyTo(ms);
        Load(ms.ToArray());
    }
}
