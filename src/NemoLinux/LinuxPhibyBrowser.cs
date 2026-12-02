using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Threading;
using NemoPc.Core.Ai;

namespace NemoLinux;

internal sealed class LinuxPhibyBrowser : IPhibyBrowser
{
    private readonly NativeWebView _view = new();
    private TaskCompletionSource<WebNavigation>? _navigation;
    private WebNavigation? _navigationFailure;
    private string? _currentUrl;
    public Func<bool>? IsEnabled { get; set; }
    public event Action<string>? LocationChanged;

    public LinuxPhibyBrowser()
    {
        _view.NavigationStarted += (_, e) =>
        {
            if (IsEnabled?.Invoke() == false)
            {
                e.Cancel = true;
                _navigationFailure = new WebNavigation(false, e.Request?.ToString() ?? "", "", "L'accès Internet est désactivé.");
                _navigation?.TrySetResult(_navigationFailure);
                return;
            }
            var request = e.Request;
            if (request is null)
            {
                e.Cancel = true;
                _navigationFailure = new WebNavigation(false, "", "", "Adresse de navigation absente.");
                _navigation?.TrySetResult(_navigationFailure);
                return;
            }
            var verdict = WebUrlPolicy.Check(request.ToString(), WebContext.Free);
            if (!verdict.Ok)
            {
                e.Cancel = true;
                _navigationFailure = new WebNavigation(false, request.ToString(), "", verdict.Reason);
                _navigation?.TrySetResult(_navigationFailure);
            }
        };
        _view.NavigationCompleted += (_, e) =>
        {
            var failure = _navigationFailure;
            _navigationFailure = null;
            var result = failure ?? new WebNavigation(e.IsSuccess, e.Request?.ToString() ?? CurrentUrl ?? "", "");
            if (result.Ok)
            {
                _currentUrl = result.Url;
                LocationChanged?.Invoke(result.Url);
            }
            _navigation?.TrySetResult(result);
        };
        _view.NewWindowRequested += (_, e) => e.Handled = true;
    }

    public NativeWebView View => _view;
    public string? CurrentUrl => _currentUrl;
    public void Stop() => Dispatcher.UIThread.Post(() => _view.Stop());

    public async Task<WebNavigation> NavigateAsync(Uri uri, CancellationToken ct)
    {
        if (IsEnabled?.Invoke() != true) return new WebNavigation(false, uri.ToString(), "", "L'accès Internet est désactivé.");
        var verdict = WebUrlPolicy.Check(uri.ToString(), WebContext.Free);
        if (!verdict.Ok) return new WebNavigation(false, uri.ToString(), "", verdict.Reason);
        var wait = NewNavigation(ct);
        await Dispatcher.UIThread.InvokeAsync(() => _view.Navigate(verdict.Uri!));
        return await wait;
    }

    public async Task<WebNavigation> BackAsync(CancellationToken ct)
    {
        if (IsEnabled?.Invoke() != true) return new WebNavigation(false, CurrentUrl ?? "", "", "L'accès Internet est désactivé.");
        if (!await Dispatcher.UIThread.InvokeAsync(() => _view.CanGoBack)) return new WebNavigation(false, CurrentUrl ?? "", "", "Aucune page précédente.");
        var wait = NewNavigation(ct);
        await Dispatcher.UIThread.InvokeAsync(() => _view.GoBack());
        return await wait;
    }

    public async Task<WebPage> ReadAsync(bool numberElements, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var script = """
            (() => {
              const clean = e => (e?.innerText || e?.getAttribute('aria-label') || e?.getAttribute('title') || e?.getAttribute('placeholder') || '').replace(/\\s+/g,' ').trim();
              const visible = e => !!(e.getClientRects().length && getComputedStyle(e).visibility !== 'hidden');
              const elements = Array.from(document.querySelectorAll('a,button,input,textarea,select,[role=button],[contenteditable=true]')).filter(visible).slice(0,150);
              elements.forEach((e,i) => e.setAttribute('data-nemo-linux-id', String(i+1)));
              const list = elements.map((e,i) => ({ id:i+1, tag:e.tagName.toLowerCase(), type:e.type || (e.isContentEditable?'editable':''), label:clean(e).slice(0,240), name:e.name || '', autocomplete:e.autocomplete || '', href:e.href || '' }));
              const main = document.querySelector('main,article,[role=main]') || document.body;
              return JSON.stringify({url:location.href,title:document.title,text:(main?.innerText || document.body?.innerText || '').slice(0,100000),elements:list});
            })()
            """;
        var json = await InvokeScriptAsync(script);
        using var doc = JsonDocument.Parse(json ?? "{}");
        var root = doc.RootElement;
        var url = ReadString(root, "url") ?? CurrentUrl ?? "";
        var title = ReadString(root, "title") ?? "";
        var text = ReadString(root, "text") ?? "";
        var elements = new List<WebElement>();
        if (numberElements && root.TryGetProperty("elements", out var array) && array.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in array.EnumerateArray())
                if (item.TryGetProperty("id", out var id) && id.TryGetInt32(out var n))
                    elements.Add(new WebElement(n, ReadString(item, "tag") ?? "", ReadString(item, "type") ?? "", ReadString(item, "label") ?? "",
                        ReadString(item, "name") ?? "", ReadString(item, "autocomplete") ?? "", ReadString(item, "href") ?? ""));
        }
        return new WebPage(url, title, text, elements);
    }

    public async Task<IReadOnlyList<WebSearchHit>> ReadSearchResultsAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var script = """
            (() => JSON.stringify(Array.from(document.querySelectorAll('a.result__a')).slice(0,20).map(a => ({title:(a.innerText||'').trim(),url:a.href,snippet:(a.closest('.result')?.querySelector('.result__snippet')?.innerText||'').trim()}))))()
            """;
        var json = await InvokeScriptAsync(script);
        if (string.IsNullOrWhiteSpace(json)) return [];
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.ValueKind != JsonValueKind.Array ? [] : doc.RootElement.EnumerateArray()
            .Select(e => new WebSearchHit(ReadString(e, "title") ?? "", ReadString(e, "url") ?? "", ReadString(e, "snippet") ?? ""))
            .ToList();
    }

    public async Task<WebActionResult> ClickAsync(int id, CancellationToken ct)
    {
        if (id is < 1 or > PhibyWebTools.MaxListedElements) return new WebActionResult(false, "Élément invalide.");
        ct.ThrowIfCancellationRequested();
        var script = $"(() => {{ const e=document.querySelector('[data-nemo-linux-id=\\\"{id}\\\"]'); if(!e) return 'Élément absent'; e.click(); return 'ok'; }})()";
        var result = await InvokeScriptAsync(script);
        if (result == "ok") await Task.Delay(TimeSpan.FromMilliseconds(700), ct);
        return new WebActionResult(result == "ok", result == "ok" ? "Clic effectué." : result ?? "Échec du clic.");
    }

    public async Task<WebActionResult> TypeAsync(int id, string text, bool submit, CancellationToken ct)
    {
        if (id is < 1 or > PhibyWebTools.MaxListedElements) return new WebActionResult(false, "Champ invalide.");
        ct.ThrowIfCancellationRequested();
        var escaped = JsonSerializer.Serialize(text);
        var script = $"(() => {{ const e=document.querySelector('[data-nemo-linux-id=\\\"{id}\\\"]'); if(!e) return 'Champ absent'; e.focus(); if(e.isContentEditable) e.innerText={escaped}; else e.value={escaped}; e.dispatchEvent(new Event('input',{{bubbles:true}})); e.dispatchEvent(new Event('change',{{bubbles:true}})); {(submit ? "e.form?.requestSubmit();" : "")} return 'ok'; }})()";
        var result = await InvokeScriptAsync(script);
        return new WebActionResult(result == "ok", result == "ok" ? "Texte saisi." : result ?? "Échec de la saisie.");
    }

    public async Task<WebActionResult> ScrollAsync(bool down, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await InvokeScriptAsync($"window.scrollBy({{top:{(down ? "window.innerHeight * 0.8" : "-window.innerHeight * 0.8")},behavior:'smooth'}}); 'ok'");
        return new WebActionResult(true, down ? "Page défilée vers le bas." : "Page défilée vers le haut.");
    }

    private Task<WebNavigation> NewNavigation(CancellationToken ct)
    {
        var source = new TaskCompletionSource<WebNavigation>(TaskCreationOptions.RunContinuationsAsynchronously);
        _navigation = source;
        _navigationFailure = null;
        ct.Register(() => source.TrySetCanceled(ct));
        _ = Task.Delay(TimeSpan.FromSeconds(30), ct).ContinueWith(_ =>
            source.TrySetResult(new WebNavigation(false, CurrentUrl ?? "", "", "La page ne répond pas après 30 secondes.")),
            CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        return source.Task;
    }

    private async Task<string?> InvokeScriptAsync(string script)
    {
        if (IsEnabled?.Invoke() != true) throw new InvalidOperationException("L'accès Internet est désactivé.");
        return await Dispatcher.UIThread.InvokeAsync(() => _view.InvokeScript(script));
    }

    private static string? ReadString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
