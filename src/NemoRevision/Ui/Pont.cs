using System.Text.Json;
using NemoRevision.Seance;

namespace NemoRevision.Ui;

/// <summary>
/// Le même pont que l'application Android et la version Windows (<c>NemoAndroid</c>) : la page annonce
/// la fin ; c'est le SERVEUR qui la confirme.
/// </summary>
public static class Pont
{
    public const string Script = """
        (function () {
          if (window.__nemoPont) return;
          window.__nemoPont = true;
          function post(o) { try { invokeCSharpAction(JSON.stringify(o)); } catch (e) {} }
          function id(v) { return typeof v === 'string' && /^[0-9a-f]{16}$/.test(v) ? v : null; }
          window.NemoAndroid = {
            onResultPosted: function () { post({ type: 'resultPosted' }); },
            onResultPostedFor: function (v) { post({ type: 'resultPosted', exerciseId: id(v) }); },
            onNemoEvent: function (json) {
              try { var e = JSON.parse(json); if (e && typeof e.type === 'string') post(e); } catch (x) {}
            }
          };
        })();
        """;

    public static MessagePage? Lire(string? body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body ?? "");
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String)
                return null;
            string? id = root.TryGetProperty("exerciseId", out var e) && e.ValueKind == JsonValueKind.String
                && e.GetString() is { Length: 16 } s && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f') ? s : null;
            bool? completed = root.TryGetProperty("completed", out var c) && c.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? c.GetBoolean() : null;
            return new MessagePage(type.GetString()!, id, completed);
        }
        catch (JsonException) { return null; }
    }
}
