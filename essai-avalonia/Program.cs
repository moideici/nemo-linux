using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace EssaiVerrou;

/// <summary>nemo-essai URL [--minutes N] [--fenetre]</summary>
internal sealed record Options(Uri Url, TimeSpan Duration, bool Windowed)
{
    public static Options? Parse(string[] args)
    {
        Uri? url = null;
        var minutes = 3;
        var windowed = false;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--fenetre") windowed = true;
            else if (args[i] == "--minutes" && i + 1 < args.Length && int.TryParse(args[++i], out var m)) minutes = m;
            else if (Uri.TryCreate(args[i], UriKind.Absolute, out var u) && u.Scheme is "http" or "https") url = u;
            else return null;
        }
        // Jamais plus qu'une séance.
        return url is null ? null : new Options(url, TimeSpan.FromMinutes(Math.Clamp(minutes, 1, 30)), windowed);
    }
}

internal static class Program
{
    public static Options Options { get; private set; } = null!;

    [STAThread]
    public static int Main(string[] args)
    {
        if (Options.Parse(args) is not { } options)
        {
            Console.Error.WriteLine("usage : nemo-essai URL [--minutes N (1 à 30, défaut 3)] [--fenetre]");
            return 2;
        }
        Options = options;

        // Coupure de sûreté : même interface figée, le clavier est rendu avec la mort du processus.
        new Thread(() =>
        {
            Thread.Sleep(options.Duration + TimeSpan.FromSeconds(15));
            Console.Error.WriteLine("verrou levé : coupure de sûreté");
            Environment.Exit(3);
        }) { IsBackground = true }.Start();

        return AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);
    }
}

internal sealed class App : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new LockWindow(Program.Options);
        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed class LockWindow : Window
{
    /// <summary>Le pont que les pages de Nemo connaissent (NemoAndroid) : seule la fin est lue ici.</summary>
    private const string Shim = """
        (function () {
          function post(o) { invokeCSharpAction(JSON.stringify(o)); }
          window.NemoAndroid = {
            onResultPosted: function () { post({ type: 'resultPosted' }); },
            onResultPostedFor: function () { post({ type: 'resultPosted' }); },
            onNemoEvent: function (json) { try { post(JSON.parse(json)); } catch (e) {} }
          };
        })();
        """;

    private readonly Options _options;
    private readonly DateTime _end;
    private readonly NativeWebView _web = new();
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0) };
    private readonly List<Window> _covers = [];
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly nint _display = X11.XOpenDisplay(0);
    private bool _released, _reported;

    public LockWindow(Options options)
    {
        _options = options;
        _end = DateTime.UtcNow + options.Duration;
        Title = "Nemo (essai)";
        var bar = new Border { Height = 34, Background = Brushes.Black, Child = _status };
        _status.Foreground = Brushes.White;
        DockPanel.SetDock(bar, Dock.Top);
        Content = new DockPanel { Children = { bar, _web } };

        if (options.Windowed)
        {
            Width = 1100;
            Height = 800;
        }
        else
        {
            WindowDecorations = WindowDecorations.None;
            WindowState = WindowState.FullScreen;
            Topmost = true;
            ShowInTaskbar = false;
        }

        _web.WebMessageReceived += (_, e) => OnMessage(e.Body);
        _web.NavigationStarted += (_, e) =>
        {
            // La page reste sur le serveur de la séance.
            if (e.Request is { } to && to.Scheme.StartsWith("http") && to.Authority != options.Url.Authority) e.Cancel = true;
        };
        _web.NewWindowRequested += (_, e) => e.Handled = true;
        _web.NavigationCompleted += async (_, e) =>
        {
            Console.WriteLine($"page chargée : {(e.IsSuccess ? "oui" : "non")} ({_web.AdapterInfo})");
            await _web.InvokeScript(Shim);
        };
        _web.Source = options.Url;

        Opened += (_, _) => { if (!options.Windowed) CoverOtherScreens(); };
        Closing += (_, e) => e.Cancel = !_released && !options.Windowed;
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    private void CoverOtherScreens()
    {
        var mine = Screens.ScreenFromWindow(this);
        foreach (Screen screen in Screens.All.Where(s => mine is null || s.Bounds != mine.Bounds))
        {
            var cover = new Window
            {
                Background = Brushes.Black,
                WindowDecorations = WindowDecorations.None,
                Topmost = true,
                ShowInTaskbar = false,
                Position = screen.Bounds.Position,
            };
            cover.Closing += (_, e) => e.Cancel = !_released;
            cover.Show();
            cover.WindowState = WindowState.FullScreen;
            _covers.Add(cover);
        }
    }

    private void Tick()
    {
        // Sortie d'urgence : Ctrl + Alt + Maj + Q, lue directement au clavier.
        if (X11.Held(_display, [0xffe3, 0xffe4], [0xffe9, 0xffea], [0xffe1, 0xffe2], [0x71]))
        {
            Release("sortie d'urgence");
            return;
        }
        var left = _end - DateTime.UtcNow;
        if (left <= TimeSpan.Zero)
        {
            Release("temps écoulé");
            return;
        }
        _status.Text = _options.Windowed
            ? $"Essai sans verrou · {left:mm\\:ss}"
            : $"Verrouillé · {left:mm\\:ss} · urgence : Ctrl+Alt+Maj+Q";
        if (_options.Windowed) return;
        if (!IsActive) Activate();
        // Refusée tant que la page n'est pas visible : on redemande jusqu'à l'obtenir.
        if (!Gtk.Grabbed) Gtk.Grab();
        else if (!_reported)
        {
            _reported = true;
            Console.WriteLine("clavier capturé");
        }
    }

    private void OnMessage(string? body)
    {
        try
        {
            using var message = JsonDocument.Parse(body ?? "{}");
            var type = message.RootElement.TryGetProperty("type", out var t) ? t.GetString() : null;
            Console.WriteLine($"message de la page : {type}");
            // La version complète confirmera la fin auprès du serveur, comme sous Windows.
            if (type is "resultPosted" or "localResult") Release("séance terminée");
        }
        catch (JsonException) { }
    }

    private void Release(string why)
    {
        if (_released) return;
        _released = true;
        _timer.Stop();
        if (!_options.Windowed) Gtk.Ungrab();
        Console.WriteLine($"verrou levé : {why}");
        foreach (var cover in _covers) cover.Close();
        if (why == "séance terminée")
        {
            // La page de résultats reste affichée ; la fenêtre redevient ordinaire.
            Topmost = false;
            WindowState = WindowState.Maximized;
            WindowDecorations = WindowDecorations.Full;
            _status.Text = "Séance terminée : le PC est libre.";
        }
        else
        {
            // Fermer la fenêtre laisse une exception dans le composant web (WebViewDispatcher annulé) :
            // l'essai quitte directement. À résoudre dans la vraie application.
            Environment.Exit(0);
        }
    }
}
