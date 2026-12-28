using System.Diagnostics;

namespace NemoRevision.Systeme;

/// <summary>Les usages du bureau Linux : notifications et démarrage avec la session.</summary>
public static class Bureau
{
    public static void Notifier(string titre, string texte)
    {
        Journal.Ecrire($"Notification : {titre} — {texte}");
        try
        {
            var start = new ProcessStartInfo("notify-send") { UseShellExecute = false };
            foreach (var a in new[] { "--app-name=Nemo", "--icon=nemo-revision", titre, texte }) start.ArgumentList.Add(a);
            Process.Start(start);
        }
        catch (System.ComponentModel.Win32Exception) { Journal.Ecrire("notify-send absent (paquet libnotify-bin)."); }
    }

    private static string FichierDemarrage => Path.Combine(
        Dossiers.Base(Environment.SpecialFolder.ApplicationData), "autostart", "nemo-revision.desktop");

    public static bool Demarrage
    {
        get => File.Exists(FichierDemarrage);
        set
        {
            if (!value)
            {
                File.Delete(FichierDemarrage);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(FichierDemarrage)!);
            File.WriteAllText(FichierDemarrage, $"""
                [Desktop Entry]
                Type=Application
                Name=Nemo
                Exec="{Environment.ProcessPath}" --fond
                Icon=nemo-revision
                X-GNOME-Autostart-enabled=true

                """);
        }
    }
}
