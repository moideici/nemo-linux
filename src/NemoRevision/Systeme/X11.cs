using System.Runtime.InteropServices;

namespace NemoRevision.Systeme;

/// <summary>Le peu de Xlib qu'il faut, sur une connexion à part.</summary>
internal static partial class X11
{
    private const string Lib = "libX11.so.6";

    [LibraryImport(Lib)] public static partial nint XOpenDisplay(nint name);
    [LibraryImport(Lib)] private static partial byte XKeysymToKeycode(nint display, nint keysym);
    [LibraryImport(Lib)] private static partial int XQueryKeymap(nint display, [Out] byte[] keys);

    private static readonly byte[] Keys = new byte[32];

    /// <summary>Les touches sont-elles toutes enfoncées, quelle que soit la fenêtre qui a le clavier ?</summary>
    public static bool Held(nint display, params nint[][] keysyms)
    {
        XQueryKeymap(display, Keys);
        return keysyms.All(alternatives => alternatives.Any(sym =>
        {
            var code = XKeysymToKeycode(display, sym);
            return code != 0 && (Keys[code / 8] & (1 << (code % 8))) != 0;
        }));
    }
}
