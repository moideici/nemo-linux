using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using NemoPc.Core.Assistants;
using NemoPc.Core.Homework;

namespace NemoLinux;

/// <summary>Visible Claude/ChatGPT window used by Jacob. The app only submits prompts and reads the resulting conversation.</summary>
internal sealed class LinuxJacobSiteWindow : IJacobSiteWindow, IDisposable
{
    private sealed class Page(string lane, LinuxJacobSiteWindow owner) : ISiteStage
    {
        public readonly string Lane = lane;
        public readonly SemaphoreSlim Gate = new(1, 1);
        public Window? Window;
        public NativeWebView? View;
        public AssistantSite? Site;
        public string? Key;
        public SitePageState Before = new(false, 0, 0, "", false, false, false);
        public bool Closing;

        public void Reveal(SiteNeed why)
        {
            owner.OnNeedsStudent?.Invoke(why, Site?.Label ?? owner._selectedSite().Label);
            if (Window is { } window) Dispatcher.UIThread.Post(() => { window.Show(); window.Activate(); });
        }

        // The Linux site window stays visible so the student can see the conversation and any provider prompt.
        public void Conceal() { }
    }

    private readonly Func<AssistantSite> _selectedSite;
    private readonly Dictionary<string, Page> _pages;
    private bool _disposed;
    private readonly string _nemoDataDirectory;
    private readonly string _profileDirectory;
    public event Action<SiteNeed, string>? OnNeedsStudent;
    public event Action<string>? OnNavigationBlocked;

    public LinuxJacobSiteWindow(Func<AssistantSite> selectedSite)
    {
        _selectedSite = selectedSite;
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        var root = string.IsNullOrWhiteSpace(dataHome) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share") : dataHome;
        _nemoDataDirectory = Path.GetFullPath(Path.Combine(root, "nemo-linux"));
        _profileDirectory = Path.Combine(_nemoDataDirectory, "jacob-sites");
        Directory.CreateDirectory(_profileDirectory);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(_profileDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        _pages = new Dictionary<string, Page>(StringComparer.Ordinal)
        {
            ["chat"] = new Page("chat", this),
            ["travail"] = new Page("travail", this)
        };
    }

    private Page PageFor(string key) => key.StartsWith("plan:", StringComparison.Ordinal) || key.StartsWith("relecture:", StringComparison.Ordinal)
        ? _pages["travail"] : _pages["chat"];

    public bool HasConversation(string key)
    {
        var page = PageFor(key);
        return page.Window is not null && page.Key == key && page.Site == _selectedSite();
    }

    public async Task DepositAsync(string key, string prompt, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var page = PageFor(key);
        await page.Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var site = _selectedSite();
            if (page.Window is not null && page.Site != site)
                await Dispatcher.UIThread.InvokeAsync(() => ClosePage(page));

            if (page.Window is null)
                await Dispatcher.UIThread.InvokeAsync(() => CreatePage(page, site));

            if (page.Key != key)
            {
                await NavigateAsync(page, new Uri(site.NewChatUrl), ct).ConfigureAwait(false);
                page.Key = key;
            }

            var before = await ProbeAsync(page, 0, ct).ConfigureAwait(false);
            page.Before = before is null ? new SitePageState(false, 0, 0, "", false, false, false) : before with { Reply = "" };
            await InvokeScriptAsync(page, FillComposerScript(site.Adapt(prompt)), ct).ConfigureAwait(false);
            await Dispatcher.UIThread.InvokeAsync(() => page.Window?.Show());
        }
        finally
        {
            page.Gate.Release();
        }
    }

    public Task<SiteAnswer> FollowAsync(string key, bool wantReply, CancellationToken ct)
    {
        var page = PageFor(key);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var before = page.Before;
        return SiteFollower.RunAsync(token => page.Key == key ? ProbeAsync(page, before.Assistants, token) : Task.FromResult<SitePageState?>(null),
            before, wantReply, page, () => clock.Elapsed, (span, token) => Task.Delay(span, token), ct);
    }

    public async Task OpenForStudentAsync(CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var page = _pages["chat"];
        await page.Gate.WaitAsync(ct);
        try
        {
            var site = _selectedSite();
            if (page.Window is not null && page.Site != site)
                await Dispatcher.UIThread.InvokeAsync(() => ClosePage(page));
            if (page.Window is null)
                await Dispatcher.UIThread.InvokeAsync(() => CreatePage(page, site));
            await Dispatcher.UIThread.InvokeAsync(() => { page.Window!.Show(); page.Window.Activate(); });
            if (page.Key is null) await NavigateAsync(page, new Uri(site.HomeUrl), ct);
        }
        finally
        {
            page.Gate.Release();
        }
    }

    public async Task ForgetAccountAsync(CancellationToken ct)
    {
        var acquired = new List<Page>();
        try
        {
            foreach (var page in _pages.Values)
            {
                await page.Gate.WaitAsync(ct);
                acquired.Add(page);
            }
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                foreach (var page in _pages.Values) ClosePage(page);
            });
            var profile = Path.GetFullPath(_profileDirectory);
            if (!Path.GetFileName(profile).Equals("jacob-sites", StringComparison.Ordinal) ||
                !string.Equals(Path.GetDirectoryName(profile), _nemoDataDirectory, StringComparison.Ordinal))
                throw new InvalidOperationException("Le chemin du profil de site ne correspond pas au dossier Nemo attendu.");
            if (Directory.Exists(profile)) Directory.Delete(profile, recursive: true);
            Directory.CreateDirectory(profile);
            if (OperatingSystem.IsLinux()) File.SetUnixFileMode(profile, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        finally
        {
            for (var i = acquired.Count - 1; i >= 0; i--) acquired[i].Gate.Release();
        }
    }

    private void CreatePage(Page page, AssistantSite site)
    {
        var view = new NativeWebView { MinWidth = 720, MinHeight = 480 };
        view.EnvironmentRequested += (_, args) =>
        {
            if (args is LinuxWpeWebViewEnvironmentRequestedEventArgs wpe)
            {
                var cache = Path.Combine(_profileDirectory, "cache");
                Directory.CreateDirectory(cache);
                if (OperatingSystem.IsLinux()) File.SetUnixFileMode(cache, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                wpe.DataDirectory = _profileDirectory;
                wpe.CacheDirectory = cache;
            }
            else if (args is GtkWebViewEnvironmentRequestedEventArgs gtk)
            {
                var cache = Path.Combine(_profileDirectory, "cache");
                Directory.CreateDirectory(cache);
                if (OperatingSystem.IsLinux()) File.SetUnixFileMode(cache, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                gtk.BaseDataDirectory = _profileDirectory;
                gtk.BaseCacheDirectory = cache;
            }
        };
        view.NavigationStarted += (_, e) =>
        {
            if (!IsAllowed(site, e.Request?.ToString()))
            {
                e.Cancel = true;
                var host = Uri.TryCreate(e.Request?.ToString(), UriKind.Absolute, out var blocked) ? blocked.Host : "adresse inconnue";
                OnNavigationBlocked?.Invoke(host);
            }
        };
        view.NewWindowRequested += (_, e) => e.Handled = true;
        var window = new Window
        {
            Title = "Jacob · " + site.Label,
            Width = 1040,
            Height = 760,
            MinWidth = 720,
            MinHeight = 520,
            Content = view,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        window.Closing += (_, e) =>
        {
            if (page.Closing) return;
            e.Cancel = true;
            window.Hide();
        };
        page.Window = window;
        page.View = view;
        page.Site = site;
        page.Key = null;
        window.Show();
    }

    internal static bool IsAllowed(AssistantSite site, string? address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return false;
        if (site.Owns(uri)) return true;
        if (site.IsAuthenticationHost(uri.Host)) return true;
        // Claude's sign-in can use these identity-provider hosts. Other links remain outside the embedded window.
        if (site.Id == AssistantSite.Claude.Id &&
            (uri.Host.Equals("accounts.claude.com", StringComparison.OrdinalIgnoreCase) ||
             uri.Host.Equals("accounts.google.com", StringComparison.OrdinalIgnoreCase) ||
             uri.Host.Equals("appleid.apple.com", StringComparison.OrdinalIgnoreCase) ||
             uri.Host.Equals("login.microsoftonline.com", StringComparison.OrdinalIgnoreCase) ||
             uri.Host.Equals("login.live.com", StringComparison.OrdinalIgnoreCase))) return true;
        return false;
    }

    private static async Task NavigateAsync(Page page, Uri address, CancellationToken ct)
    {
        if (page.View is null) throw new InvalidOperationException("La fenêtre du fournisseur n'est pas prête.");
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<WebViewNavigationCompletedEventArgs> handler = (_, e) => completion.TrySetResult(e.IsSuccess);
        page.View.NavigationCompleted += handler;
        try
        {
            await Dispatcher.UIThread.InvokeAsync(() => page.View.Navigate(address));
            var loaded = await completion.Task.WaitAsync(TimeSpan.FromSeconds(35), ct).ConfigureAwait(false);
            if (!loaded) throw new InvalidOperationException("La page du fournisseur n'a pas pu être chargée.");
        }
        finally
        {
            page.View.NavigationCompleted -= handler;
        }
    }

    private static async Task<SitePageState?> ProbeAsync(Page page, int skip, CancellationToken ct)
    {
        if (page.View is null) return null;
        try
        {
            var json = await InvokeScriptAsync(page, SiteProbe.Script(skip), ct).ConfigureAwait(false);
            return SitePageState.Parse(json);
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException or JsonException)
        {
            if (ex is OperationCanceledException) throw;
            return null;
        }
    }

    private static async Task<string?> InvokeScriptAsync(Page page, string script, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (page.View is null) return null;
        var view = page.View;
        return await Dispatcher.UIThread.InvokeAsync(() => view.InvokeScript(script));
    }

    private static string FillComposerScript(string text)
    {
        var json = JsonSerializer.Serialize(text);
        return $$"""
        (() => {
          const text = {{json}};
          const usable = e => !!e && e.getClientRects().length > 0 && !e.disabled && e.getAttribute('aria-disabled') !== 'true' &&
            (e.isContentEditable || e.tagName === 'TEXTAREA' || e.tagName === 'INPUT' || e.getAttribute('role') === 'textbox');
          const composer = () => {
            const exact = document.querySelector('#prompt-textarea');
            return usable(exact) ? exact : Array.from(document.querySelectorAll('main form textarea, main form [role="textbox"], main form [contenteditable="true"], div[contenteditable="true"]')).find(usable);
          };
          let tries = 0;
          const timer = setInterval(() => {
            const box = composer();
            if (!usable(box)) { if (++tries > 240) clearInterval(timer); return; }
            clearInterval(timer);
            box.focus();
            const setter = box instanceof HTMLTextAreaElement ? Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, 'value').set : null;
            if (setter) {
              setter.call(box, text);
              box.dispatchEvent(new InputEvent('input', { bubbles: true, inputType: 'insertText', data: text }));
              box.dispatchEvent(new Event('change', { bubbles: true }));
            } else {
              const range = document.createRange(); range.selectNodeContents(box);
              const selection = window.getSelection(); selection.removeAllRanges(); selection.addRange(range);
              if (!document.execCommand('insertText', false, text) || box.textContent !== text) {
                box.textContent = text;
                box.dispatchEvent(new InputEvent('input', { bubbles: true, inputType: 'insertText', data: text }));
              }
            }
            setTimeout(() => {
              const button = document.querySelector('button[data-testid="send-button"]') ||
                Array.from(document.querySelectorAll('button[aria-label]')).find(b => /send|envoyer/i.test(b.getAttribute('aria-label') || ''));
              if (button && !button.disabled && button.getAttribute('aria-disabled') !== 'true') button.click();
              else box.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true }));
            }, 300);
          }, 250);
          return 'submitted';
        })()
        """;
    }

    private void ClosePage(Page page)
    {
        if (page.Window is null) return;
        page.Closing = true;
        page.Window.Close();
        page.Window = null;
        page.View = null;
        page.Site = null;
        page.Key = null;
        page.Closing = false;
    }

    public void Close()
    {
        void ClosePages() { foreach (var page in _pages.Values) ClosePage(page); }
        if (Dispatcher.UIThread.CheckAccess()) ClosePages();
        else Dispatcher.UIThread.InvokeAsync(ClosePages).GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Close();
    }
}
