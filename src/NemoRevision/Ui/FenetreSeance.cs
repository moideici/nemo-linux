using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using NemoPc.Core.Api;
using NemoPc.Core.Locking;
using NemoRevision.Seance;
using NemoRevision.Systeme;

namespace NemoRevision.Ui;

/// <summary>La page de la séance, verrouillée (plein écran, clavier capturé) ou libre.</summary>
public sealed class FenetreSeance : Window
{
    private readonly NativeWebView _web = new();
    private readonly TextBlock _libelle = new() { Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _urgence = new() { Content = "Sortie d'urgence (5 min)", IsVisible = false };
    private readonly List<Window> _caches = [];
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly TaskCompletionSource<LockEnd> _fin = new();
    private readonly string? _serveur, _jeton;
    private readonly bool _dev;
    private Verrou? _verrou;
    private bool _verrouillee, _avance;
    private Uri? _origine;
    private nint _display;
    private Action<string>? _finiLibre;
    private readonly Garde _garde = new();
    private readonly Relance _relance;
    private bool _annulee;
    private string? _message;

    public FenetreSeance(string? serveur, string? jeton, Dossiers dossiers, bool dev)
    {
        (_serveur, _jeton, _dev) = (serveur, jeton, dev);
        _relance = new Relance(dossiers.Relance);
        Title = "Nemo";
        Width = 1100;
        Height = 800;
        var bar = new DockPanel { Margin = new Thickness(12, 4) };
        DockPanel.SetDock(_urgence, Dock.Right);
        bar.Children.Add(_urgence);
        bar.Children.Add(_libelle);
        var fond = new Border { Background = Brushes.Black, Child = bar };
        // Barre noire : thème sombre, sinon le bouton devient noir sur noir au survol.
        var haut = new ThemeVariantScope { RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark, Child = fond };
        DockPanel.SetDock(haut, Dock.Top);
        Content = new DockPanel { Children = { haut, _web } };

        _web.EnvironmentRequested += (_, e) =>
        {
            // La page garde sa file d'envoi et sa session d'un lancement à l'autre.
            if (e is GtkWebViewEnvironmentRequestedEventArgs gtk) gtk.BaseDataDirectory = dossiers.Web;
        };
        _web.WebMessageReceived += (_, e) =>
        {
            if (Pont.Lire(e.Body) is not { } message) return;
            if (_verrou is not null) _verrou.Recevoir(message, _web.Source?.AbsoluteUri);
            else if (message is { Type: "resultPosted", Completed: not false }
                && (message.ExerciseId ?? SessionStatusPolicy.ExerciseIdOf(_web.Source?.AbsoluteUri)) is { } exercice)
                _finiLibre?.Invoke(exercice);
        };
        _web.NavigationStarted += (_, e) =>
        {
            // La fenêtre reste sur le serveur de la séance : jamais un navigateur ordinaire.
            if (e.Request is { } to && to.Scheme.StartsWith("http") && _origine is not null && to.Authority != _origine.Authority)
                e.Cancel = _annulee = true;
        };
        _web.AdapterCreated += (_, _) => _verrou?.ComposantPret();
        _web.ProcessTerminated += (_, _) => _verrou?.PagePerdue();
        _web.NewWindowRequested += (_, e) => e.Handled = true;
        _web.NavigationCompleted += async (_, e) =>
        {
            // Une navigation refusée par nous n'est pas une page injoignable.
            if (_annulee && !e.IsSuccess) { _annulee = false; return; }
            var chargee = e.IsSuccess && await PageDuServeurAsync();
            _verrou?.PageChargee(chargee);
            if (!chargee) return;
            await _web.InvokeScript(Pont.Script);
            if (_verrou is not null) await _web.InvokeScript(PageLockContract.UpdateScript(_verrou.Session.EndsAt, null));
        };
        _urgence.Click += async (_, _) =>
        {
            if (_verrou is not null) _message = await _verrou.SortieUrgenceAsync();
        };
        Closing += (_, e) => e.Cancel = _verrouillee;
        _timer.Tick += async (_, _) => await AvancerAsync();
    }

    /// <summary>WebKitGTK dit « réussi » même pour sa propre page d'erreur, restée sur <c>about:blank</c>.</summary>
    private async Task<bool> PageDuServeurAsync()
    {
        try { return (await _web.InvokeScript("location.protocol"))?.Contains("http") == true; }
        catch (Exception ex)
        {
            Journal.Ecrire("Page illisible : " + ex.Message);
            return false;
        }
    }

    public void Afficher(string url)
    {
        url = ExerciseSignIn.WithKey(url, _serveur, _jeton);
        _origine = new Uri(url);
        _web.Source = _origine;
    }

    /// <summary>Séance libre : à échéance la fenêtre se ferme, sauf si la séance est finie.</summary>
    public void Libre(string url, int minutes, Action<string> fini)
    {
        var finie = false;
        _finiLibre = exercice => { finie = true; fini(exercice); };
        var echeance = new DispatcherTimer { Interval = TimeSpan.FromMinutes(Math.Clamp(minutes, 1, 30)) };
        echeance.Tick += (_, _) =>
        {
            echeance.Stop();
            if (!finie) Close();
        };
        Closed += (_, _) => echeance.Stop();
        echeance.Start();
        _libelle.Text = $"Séance sans verrou · jusqu'à {DateTime.Now.AddMinutes(minutes):HH:mm}";
        WindowState = WindowState.Maximized;
        Afficher(url);
        Show();
    }

    /// <summary>Charge la page hors de l'écran : le « service worker » du site la garde pour le hors ligne.</summary>
    public async Task<bool> PrechargerAsync(string url)
    {
        var charge = new TaskCompletionSource<bool>();
        _web.NavigationCompleted += async (_, e) => charge.TrySetResult(e.IsSuccess && await PageDuServeurAsync());
        ShowActivated = false;
        ShowInTaskbar = false;
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(-4000, -4000);
        Afficher(url);
        Show();
        var ok = await Task.WhenAny(charge.Task, Task.Delay(TimeSpan.FromSeconds(30))) == charge.Task && charge.Task.Result;
        // Le temps de ranger les ressources avant de fermer.
        if (ok) await Task.Delay(TimeSpan.FromSeconds(10));
        Close();
        return ok;
    }

    public Task<LockEnd> VerrouillerAsync(Verrou verrou)
    {
        _verrou = verrou;
        _display = X11.XOpenDisplay(0);
        Afficher(verrou.Url);
        Bloquer();
        Show();
        _timer.Start();
        _garde.Armer(verrou.Session.EndsAt - DateTimeOffset.Now);
        _relance.Demarrer(verrou.Session.EndsAt, _dev);
        return _fin.Task;
    }

    private void Bloquer()
    {
        _verrouillee = true;
        WindowDecorations = WindowDecorations.None;
        WindowState = WindowState.FullScreen;
        Topmost = true;
        ShowInTaskbar = false;
        _urgence.IsVisible = true;
        Dispatcher.UIThread.Post(() =>
        {
            if (!_verrouillee) return;
            var mien = Screens.ScreenFromWindow(this);
            foreach (Screen screen in Screens.All.Where(s => mien is not null && s.Bounds != mien.Bounds))
            {
                var cache = new Window
                {
                    Background = Brushes.Black, WindowDecorations = WindowDecorations.None, Topmost = true,
                    ShowInTaskbar = false, Position = screen.Bounds.Position,
                };
                cache.Closing += (_, e) => e.Cancel = _verrouillee;
                cache.Show();
                cache.WindowState = WindowState.FullScreen;
                _caches.Add(cache);
            }
        }, DispatcherPriority.Background);
    }

    private void Liberer()
    {
        _verrouillee = false;
        Gtk.Ungrab();
        Topmost = false;
        ShowInTaskbar = true;
        WindowDecorations = WindowDecorations.Full;
        WindowState = WindowState.Maximized;
        _urgence.IsVisible = false;
        foreach (var cache in _caches) cache.Close();
        _caches.Clear();
    }

    private async Task AvancerAsync()
    {
        _garde.Battre();
        if (_verrou is null || _avance) return;
        _avance = true;
        try
        {
            var fin = await _verrou.AvancerAsync();
            // Essais sur une machine nouvelle (--dev) : Ctrl+Alt+Maj+Q lève le verrou.
            if (_dev && X11.Held(_display, [0xffe3, 0xffe4], [0xffe9, 0xffea], [0xffe1, 0xffe2], [0x71]))
                fin = _verrou.Session.Abort();
            if (fin != LockEnd.None)
            {
                _timer.Stop();
                _garde.Desarmer();
                _relance.Annuler();
                // La page attendait la libération : on la lui annonce.
                _ = _web.InvokeScript(PageLockContract.UpdateScript(_verrou.Session.EndsAt, DateTimeOffset.Now));
                Liberer();
                _libelle.Text = fin == LockEnd.Completed ? "Séance terminée : le PC est libre." : "PC déverrouillé.";
                _verrou = null;
                _fin.TrySetResult(fin);
                return;
            }
            if (_verrou.Pause.Active)
            {
                if (_verrouillee) Liberer();
            }
            else
            {
                if (!_verrouillee) Bloquer();
                if (!IsActive) Activate();
                if (!Gtk.Grabbed) Gtk.Grab();
            }
            if (_verrou.DoitRecharger() && _origine is not null) _web.Navigate(_origine);
            _libelle.Text = _message is null ? _verrou.Libelle() : $"{_verrou.Libelle()} · {_message}";
        }
        catch (Exception ex) { Journal.Ecrire("Verrou : " + ex); }
        finally { _avance = false; }
    }
}
