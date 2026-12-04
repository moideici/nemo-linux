namespace NemoLinux;

/// <summary>
/// Le test de démarrage lancé par <c>scripts/update-linux.sh</c> après une bascule : il vérifie que la nouvelle
/// installation peut charger ses ressources sans ouvrir de fenêtre. Un code non nul déclenche le retour à l'ancienne version.
/// </summary>
internal static class LinuxSelfCheck
{
    public static int Run()
    {
        try
        {
            if (LinuxReleaseNotesStore.LoadEmbedded().Count == 0) return 1;
            if (LinuxInstanceIpc.TabIndex("home") != 0) return 1;
            if (LinuxInstanceIpc.TabIndex("phiby") != 2) return 1;
            if (LinuxUpdater.ParseManifest("{}", new Uri("https://example.invalid/manifest.json")) is not null) return 1;
            return 0;
        }
        catch (Exception ex)
        {
            LinuxDiagnosticLog.RecordFault("desktop", ex);
            return 1;
        }
    }
}
