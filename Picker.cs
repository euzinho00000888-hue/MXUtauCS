using System;
using System.IO;
using System.Linq;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Android.Widget;

[assembly: Android.App.UsesPermission("android.permission.MANAGE_EXTERNAL_STORAGE")]
[assembly: Android.App.UsesPermission("android.permission.READ_EXTERNAL_STORAGE")]
[assembly: Android.App.Application(RequestLegacyExternalStorage = true)]

namespace MXUtau;

public static class Picker
{
    public static void Show(Activity a, string[] extensions, Action<string> pick, Action system)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            if (!Android.OS.Environment.IsExternalStorageManager)
            {
                new AlertDialog.Builder(a).SetTitle("Acesso aos arquivos")
                    .SetMessage("Para o seletor do MXUtau, permita o acesso a todos os arquivos e toque de novo.")
                    .SetPositiveButton("Permitir", (s, e) => a.StartActivity(new Intent(Settings.ActionManageAppAllFilesAccessPermission, Android.Net.Uri.Parse("package:" + a.PackageName))))
                    .SetNegativeButton("Usar o do Android", (s, e) => system()).Show();
                return;
            }
        }
        else if (a.CheckSelfPermission(Android.Manifest.Permission.ReadExternalStorage) != Permission.Granted)
        {
            a.RequestPermissions(new[] { Android.Manifest.Permission.ReadExternalStorage }, 9);
            return;
        }
        Open(a, "/storage/emulated/0", extensions, pick, system);
    }

    static void Open(Activity a, string dir, string[] extensions, Action<string> pick, Action system)
    {
        string[] entries;
        try
        {
            entries = Directory.GetDirectories(dir).Where(d => !System.IO.Path.GetFileName(d).StartsWith('.')).OrderBy(d => d)
                .Concat(Directory.GetFiles(dir).Where(f => extensions.Any(x => f.EndsWith(x, StringComparison.OrdinalIgnoreCase))).OrderBy(f => f))
                .ToArray();
        }
        catch (Exception e) { Toast.MakeText(a, e.Message, ToastLength.Long).Show(); system(); return; }
        var names = entries.Select(p => (Directory.Exists(p) ? "📁 " : "🎵 ") + System.IO.Path.GetFileName(p)).ToList();
        bool up = dir != "/storage/emulated/0";
        if (up) names.Insert(0, "⬆ Voltar");
        new AlertDialog.Builder(a).SetTitle(dir.Replace("/storage/emulated/0", "Armazenamento"))
            .SetItems(names.ToArray(), (s, e) =>
            {
                if (up && e.Which == 0) { Open(a, System.IO.Path.GetDirectoryName(dir), extensions, pick, system); return; }
                var path = entries[e.Which - (up ? 1 : 0)];
                if (Directory.Exists(path)) Open(a, path, extensions, pick, system);
                else pick(path);
            })
            .SetNeutralButton("Usar o do Android", (s, e) => system())
            .SetNegativeButton("Cancelar", (s, e) => { }).Show();
    }
}
