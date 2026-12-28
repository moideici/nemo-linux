using System.Runtime.InteropServices;
using System.Text;

namespace NemoRevision.Systeme;

/// <summary>Une application visible : ses noms (programme, classe de fenêtre), le titre, et si elle a le clavier.</summary>
public sealed record FenetreOuverte(nint Id, int Pid, string Titre, IReadOnlyList<string> Noms, bool Active);

/// <summary>Les fenêtres ouvertes, lues auprès du gestionnaire de fenêtres (X11, conventions EWMH).</summary>
public static partial class Fenetres
{
    private const string Lib = "libX11.so.6";
    private static nint _display;

    [LibraryImport(Lib)] private static partial nint XDefaultRootWindow(nint display);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial nint XInternAtom(nint display, string name, int onlyIfExists);
    [LibraryImport(Lib)] private static partial int XGetWindowProperty(nint display, nint window, nint property, nint offset, nint length, int delete,
        nint type, out nint actualType, out int format, out nint items, out nint bytesAfter, out nint data);
    [LibraryImport(Lib)] private static partial int XFree(nint data);
    [LibraryImport(Lib)] private static partial int XSendEvent(nint display, nint window, int propagate, nint mask, ref Evenement evenement);
    [LibraryImport(Lib)] private static partial int XFlush(nint display);

    [StructLayout(LayoutKind.Explicit, Size = 192)]
    private struct Evenement
    {
        [FieldOffset(0)] public int Type;
        [FieldOffset(32)] public nint Fenetre;
        [FieldOffset(40)] public nint Message;
        [FieldOffset(48)] public int Format;
        [FieldOffset(56)] public nint Horodatage;
        [FieldOffset(64)] public nint Source;
    }

    private static nint Display => _display != 0 ? _display : _display = X11.XOpenDisplay(0);

    private static (nint Data, int Items, int Format)? Propriete(nint fenetre, string nom)
    {
        if (XGetWindowProperty(Display, fenetre, XInternAtom(Display, nom, 0), 0, 4096, 0, 0,
                out _, out var format, out var items, out _, out var data) != 0 || data == 0) return null;
        if (items == 0) { XFree(data); return null; }
        return (data, (int)items, format);
    }

    /// <summary>Format 32 : X rend un tableau de « long », 8 octets chacun sur 64 bits.</summary>
    private static List<nint> Nombres(nint fenetre, string nom)
    {
        if (Propriete(fenetre, nom) is not { } p) return [];
        var result = new List<nint>();
        if (p.Format == 32)
            for (var i = 0; i < p.Items; i++) result.Add(Marshal.ReadIntPtr(p.Data, i * nint.Size));
        XFree(p.Data);
        return result;
    }

    private static string Texte(nint fenetre, string nom)
    {
        if (Propriete(fenetre, nom) is not { } p) return "";
        var octets = new byte[p.Format == 8 ? p.Items : 0];
        Marshal.Copy(p.Data, octets, 0, octets.Length);
        XFree(p.Data);
        return Encoding.UTF8.GetString(octets);
    }

    public static IReadOnlyList<FenetreOuverte> Lister()
    {
        if (Display == 0) return [];
        var racine = XDefaultRootWindow(Display);
        var active = Nombres(racine, "_NET_ACTIVE_WINDOW").FirstOrDefault();
        var ordinaires = new[] { "_NET_WM_WINDOW_TYPE_DOCK", "_NET_WM_WINDOW_TYPE_DESKTOP" }.Select(n => XInternAtom(Display, n, 0)).ToHashSet();
        var result = new List<FenetreOuverte>();
        foreach (var id in Nombres(racine, "_NET_CLIENT_LIST"))
        {
            if (Nombres(id, "_NET_WM_WINDOW_TYPE").Any(ordinaires.Contains)) continue; // barre et bureau
            var pid = (int)Nombres(id, "_NET_WM_PID").FirstOrDefault();
            var noms = Texte(id, "WM_CLASS").Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (NomProgramme(pid) is { } programme) noms.Add(programme);
            var titre = Texte(id, "_NET_WM_NAME");
            result.Add(new FenetreOuverte(id, pid, titre.Length > 0 ? titre : Texte(id, "WM_NAME"), noms, id == active));
        }
        return result;
    }

    private static string? NomProgramme(int pid)
    {
        if (pid <= 0) return null;
        try { return Path.GetFileName(new FileInfo($"/proc/{pid}/exe").LinkTarget); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Comme un clic sur la croix : l'application peut proposer d'enregistrer.</summary>
    public static void Fermer(FenetreOuverte fenetre)
    {
        var evenement = new Evenement { Type = 33 /* ClientMessage */, Fenetre = fenetre.Id, Message = XInternAtom(Display, "_NET_CLOSE_WINDOW", 0), Format = 32, Source = 2 };
        XSendEvent(Display, XDefaultRootWindow(Display), 0, (1 << 19) | (1 << 20), ref evenement);
        XFlush(Display);
    }
}
