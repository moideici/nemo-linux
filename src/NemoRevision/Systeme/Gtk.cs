using System.Runtime.InteropServices;

namespace NemoRevision.Systeme;

/// <summary>
/// La capture du clavier doit venir de la connexion X de la page web (GTK) : prise depuis une
/// autre connexion, elle avale la frappe destinée à la page. Tout se fait sur le fil de GTK.
/// </summary>
internal static unsafe partial class Gtk
{
    private const string GLib = "libglib-2.0.so.0";
    private const string Gdk = "libgdk-3.so.0";
    private const string GtkLib = "libgtk-3.so.0";

#pragma warning disable CS0649 // Rempli par GLib.
    private struct GList { public nint Data; public nint Next; public nint Prev; }
#pragma warning restore CS0649

    [LibraryImport(GLib)] private static partial uint g_idle_add(delegate* unmanaged<nint, int> function, nint data);
    [LibraryImport(GLib)] private static partial void g_list_free(nint list);
    [LibraryImport(GtkLib)] private static partial nint gtk_window_list_toplevels();
    [LibraryImport(GtkLib)] private static partial nint gtk_widget_get_window(nint widget);
    [LibraryImport(Gdk)] private static partial nint gdk_display_get_default();
    [LibraryImport(Gdk)] private static partial nint gdk_display_get_default_seat(nint display);
    [LibraryImport(Gdk)] private static partial int gdk_window_is_viewable(nint window);
    [LibraryImport(Gdk)] private static partial int gdk_seat_grab(nint seat, nint window, int capabilities, int ownerEvents,
        nint cursor, nint evt, nint prepare, nint data);
    [LibraryImport(Gdk)] private static partial void gdk_seat_ungrab(nint seat);

    private static volatile bool _grabbed;

    public static bool Grabbed => _grabbed;

    public static void Grab() => g_idle_add(&GrabNow, 0);

    public static void Ungrab() => g_idle_add(&UngrabNow, 0);

    [UnmanagedCallersOnly]
    private static int GrabNow(nint data)
    {
        const int Keyboard = 1 << 3;
        var seat = gdk_display_get_default_seat(gdk_display_get_default());
        var list = gtk_window_list_toplevels();
        for (var node = (GList*)list; node != null; node = (GList*)node->Next)
        {
            var window = gtk_widget_get_window(node->Data);
            if (window == 0 || gdk_window_is_viewable(window) == 0) continue;
            // 0 : GDK_GRAB_SUCCESS.
            if (gdk_seat_grab(seat, window, Keyboard, 1, 0, 0, 0, 0) == 0)
            {
                _grabbed = true;
                break;
            }
        }
        g_list_free(list);
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int UngrabNow(nint data)
    {
        gdk_seat_ungrab(gdk_display_get_default_seat(gdk_display_get_default()));
        _grabbed = false;
        return 0;
    }
}
