using System.Diagnostics;
using System.Text.Json;
using NemoPc.Core.Ai;
using NemoPc.Core.Homework;

namespace NemoLinux;

/// <summary>Linux context reads for Phiby. Each source is enabled only by a temporary user-controlled permission.</summary>
internal sealed class LinuxPhibyEnvironment : IPhibyEnvironment
{
    private const int MaxCaptureBytes = 16 * 1024 * 1024;
    private const int MaxClipboardChars = 200_000;
    private readonly object _gate = new();
    private OpenDocument? _document;

    public bool ScreenAllowed { get; set; }
    public bool ClipboardAllowed { get; set; }
    public OpenDocument? Document { get { lock (_gate) return _document is { } d && File.Exists(d.Path) ? d : null; } }

    public void SetDocument(string? path)
    {
        lock (_gate)
            _document = path is not null && File.Exists(path)
                ? new OpenDocument(Path.GetFileName(path), path, "fichier choisi dans Nemo")
                : null;
    }

    public async Task<ImagePart?> CaptureScreenAsync(CancellationToken ct)
    {
        if (!OperatingSystem.IsLinux() || !ScreenAllowed || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))) return null;
        try
        {
            var bytes = await RunBytesAsync("grim", ["-"], MaxCaptureBytes, TimeSpan.FromSeconds(15), ct).ConfigureAwait(false);
            return bytes is { Length: > 0 } ? new ImagePart("image/png", Convert.ToBase64String(bytes)) : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
        {
            if (ex is OperationCanceledException) throw;
            return null;
        }
    }

    public string? ActiveWindowTitle()
    {
        if (!OperatingSystem.IsLinux() || !ScreenAllowed || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("HYPRLAND_INSTANCE_SIGNATURE"))) return null;
        try
        {
            var bytes = RunBytesAsync("hyprctl", ["activewindow", "-j"], 128 * 1024, TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
            if (bytes is null) return null;
            using var json = JsonDocument.Parse(bytes);
            var root = json.RootElement;
            var title = root.TryGetProperty("title", out var t) ? t.GetString() : null;
            var app = root.TryGetProperty("class", out var c) ? c.GetString() : null;
            return string.Join(" · ", new[] { app, title }.Where(s => !string.IsNullOrWhiteSpace(s)));
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or JsonException or OperationCanceledException)
        {
            return null;
        }
    }

    public string? ClipboardText()
    {
        if (!OperatingSystem.IsLinux() || !ClipboardAllowed) return null;
        var wayland = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
        var tool = wayland ? "wl-paste" : "xclip";
        var args = wayland ? new[] { "--no-newline", "--type", "text/plain" } : new[] { "-o", "-selection", "clipboard" };
        try
        {
            var bytes = RunBytesAsync(tool, args, MaxClipboardChars * 4, TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
            if (bytes is null) return null;
            var text = System.Text.Encoding.UTF8.GetString(bytes);
            return text.Length > MaxClipboardChars ? text[..MaxClipboardChars] + "\n[… extrait limité]" : text;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
        {
            return null;
        }
    }

    public OpenDocument? OpenDocument() => Document;
    public CaptureGeometry? LastCapture => null;

    private static async Task<byte[]?> RunBytesAsync(string executable, IReadOnlyList<string> arguments, int limit, TimeSpan timeout, CancellationToken ct)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = false, CreateNoWindow = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start);
        if (process is null) return null;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(timeout);
        using var output = new MemoryStream();
        var stream = process.StandardOutput.BaseStream;
        var buffer = new byte[16 * 1024];
        try
        {
            while (true)
            {
                var read = await stream.ReadAsync(buffer, linked.Token).ConfigureAwait(false);
                if (read == 0) break;
                if (output.Length + read > limit)
                {
                    process.Kill(entireProcessTree: true);
                    return null;
                }
                output.Write(buffer, 0, read);
            }
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            return process.ExitCode == 0 ? output.ToArray() : null;
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            if (ct.IsCancellationRequested) throw;
            return null;
        }
    }
}

internal static class LinuxPhibyToolSource
{
    public static IToolSource Create(LinuxPhibyEnvironment environment, Func<PhibyPermissions> permissions, Func<string> coursesFolder,
        IPhibyApprover? approver = null, Func<string>? backupFolder = null) =>
        new FilteredToolSource(new PhibyTools(permissions, coursesFolder, environment, approver: approver, backupFolder: backupFolder),
            name => IsAllowed(name, permissions(), environment.Document is not null));

    internal static bool IsAllowed(string name, PhibyPermissions permissions, bool hasChosenFile) => name switch
    {
        "lire_fichier_ouvert" => permissions.OpenFile && hasChosenFile,
        "capture_ecran" or "fenetre_active" => permissions.Screen,
        "presse_papiers" => permissions.Clipboard,
        "lister_dossier" or "chercher_dans_dossier" or "lire_fichier" => permissions.Folder,
        "modifier_fichier" => permissions.Folder && permissions.Edit,
        _ => false
    };
}
