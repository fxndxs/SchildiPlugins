using System.Reflection;
using System.Text;
using Jellyfin.Plugin.SchildiConnect.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiConnect.Controllers;

/// <summary>
/// Anonymous, privacy-preserving HTML bridge pages for QR codes (<c>/SchildiConnect/s/{code}</c>, <c>/SchildiConnect/v/{code}</c>,
/// and <c>/SchildiConnect/u/{code}</c>).
/// Never leaks private item titles, posters, senders, or notes to unauthenticated visitors.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("SchildiConnect")]
public sealed class BridgeController : ControllerBase
{
    private static readonly Lazy<string> HtmlTemplate = new(LoadEmbeddedTemplate);

    private readonly IMessageService _messages;
    private readonly IVoteService _votes;
    private readonly ReleaseService _releases;

    /// <summary>Initializes a new instance of <see cref="BridgeController"/>.</summary>
    public BridgeController(IMessageService messages, IVoteService votes, ReleaseService releases)
    {
        _messages = messages;
        _votes = votes;
        _releases = releases;
    }

    /// <summary>Renders the HTML bridge for a shared media QR code or short link.</summary>
    [HttpGet("s/{code}")]
    [Produces("text/html")]
    public async Task<ContentResult> OpenShare([FromRoute] string code, CancellationToken ct = default)
    {
        ApplyPrivacyHeaders();
        var bridge = await _messages.GetShareBridgeAsync(code, ct).ConfigureAwait(false);
        var pathBase = GetPathBase();

        if (bridge is null)
        {
            var info = _messages.GetPluginInfo(null);
            return HtmlResult(StatusCodes.Status404NotFound, RenderHtml(
                info.ServerName,
                "Link abgelaufen – SchildiConnect",
                "Link nicht mehr verfügbar",
                "Dieser geteilte Link ist abgelaufen, wurde widerrufen oder existiert nicht.",
                $"<a class=\"btn btn-secondary\" href=\"{HtmlEscape($"{pathBase}/web/")}\">Zu Jellyfin Web</a>",
                "SchildiConnect"));
        }

        var encodedCode = Uri.EscapeDataString(bridge.Code);
        var encodedServerId = Uri.EscapeDataString(bridge.ServerId);
        var appUri = string.IsNullOrEmpty(bridge.ServerId)
            ? $"schildi://share/{encodedCode}"
            : $"schildi://share/{encodedCode}?serverId={encodedServerId}";
        var webUrl = string.IsNullOrEmpty(bridge.ServerId)
            ? $"{pathBase}/web/#/details?id={bridge.ItemId:N}"
            : $"{pathBase}/web/#/details?id={bridge.ItemId:N}&serverId={encodedServerId}";

        var buttons = $"<a class=\"btn btn-primary\" href=\"{HtmlEscape(appUri)}\">In Schildi öffnen</a>\n"
            + $"<a class=\"btn btn-secondary\" href=\"{HtmlEscape(webUrl)}\">In Jellyfin Web öffnen</a>";

        return HtmlResult(StatusCodes.Status200OK, RenderHtml(
            bridge.ServerName,
            $"Geteilter Inhalt – {bridge.ServerName}",
            "Geteilter Inhalt",
            "Öffne diesen Titel direkt in Schildi Player oder im Browser in Jellyfin Web.",
            buttons,
            "SchildiConnect · Titel und Hinweis werden erst nach Anmeldung geladen."));
    }

    /// <summary>Renders the HTML bridge for a movie-night voting QR code (e.g. scanned from Apple TV).</summary>
    [HttpGet("v/{code}")]
    [Produces("text/html")]
    public async Task<ContentResult> OpenVote([FromRoute] string code, CancellationToken ct = default)
    {
        ApplyPrivacyHeaders();
        var bridge = await _votes.GetVoteBridgeAsync(code, ct).ConfigureAwait(false);
        var pathBase = GetPathBase();

        if (bridge is null)
        {
            var info = _messages.GetPluginInfo(null);
            return HtmlResult(StatusCodes.Status404NotFound, RenderHtml(
                info.ServerName,
                "Abstimmung beendet – SchildiConnect",
                "Abstimmung nicht gefunden",
                "Diese Filmabend-Runde existiert nicht oder wurde bereits entfernt.",
                $"<a class=\"btn btn-secondary\" href=\"{HtmlEscape($"{pathBase}/web/")}\">Zu Jellyfin Web</a>",
                "SchildiConnect"));
        }

        var encodedCode = Uri.EscapeDataString(bridge.Code);
        var encodedServerId = Uri.EscapeDataString(bridge.ServerId);
        var appUri = string.IsNullOrEmpty(bridge.ServerId)
            ? $"schildi://vote/{encodedCode}"
            : $"schildi://vote/{encodedCode}?serverId={encodedServerId}";

        var buttons = $"<a class=\"btn btn-primary\" href=\"{HtmlEscape(appUri)}\">Jetzt in Schildi abstimmen</a>";
        return HtmlResult(StatusCodes.Status200OK, RenderHtml(
            bridge.ServerName,
            $"Filmabend-Abstimmung – {bridge.ServerName}",
            "Filmabend-Abstimmung",
            "Öffne die Abstimmung direkt in Schildi, um für deine Favoriten zu stimmen.",
            buttons,
            "SchildiConnect · Kandidaten werden erst nach Anmeldung in Schildi angezeigt."));
    }

    /// <summary>
    /// Renders the page behind a locked title's QR code. Never unlocks: messengers and mail scanners open links on their own
    /// to build a preview. On Apple devices the page forwards to Schildi, which unlocks and celebrates; the button is for
    /// everybody without the app.
    /// </summary>
    [HttpGet("u/{code}")]
    [Produces("text/html")]
    public async Task<ContentResult> OpenUnlock([FromRoute] string code, CancellationToken ct = default)
    {
        ApplyPrivacyHeaders();
        return await _releases.CountLockedAsync(code, ct).ConfigureAwait(false) switch
        {
            null => UnknownUnlockCode(),
            0 => Unlocked(code, "Schon freigeschaltet", AlreadyUnlocked),
            1 => HtmlResult(StatusCodes.Status200OK, RenderHtml(
                _messages.GetPluginInfo(null).ServerName,
                "Neuer Titel – SchildiConnect",
                "Hier wartet ein neuer Titel",
                "Noch ist er für niemanden sichtbar. Mit einem Tipp schaltest du ihn für alle auf diesem Server frei.",
                UnlockButtons(code),
                "SchildiConnect · Welcher Titel es ist, siehst du nach dem Freischalten.")),
            var count => HtmlResult(StatusCodes.Status200OK, RenderHtml(
                _messages.GetPluginInfo(null).ServerName,
                "Neue Titel – SchildiConnect",
                $"Hier warten {count} neue Titel",
                "Noch sind sie für niemanden sichtbar. Mit einem Tipp schaltest du sie für alle auf diesem Server frei.",
                UnlockButtons(code),
                "SchildiConnect · Welche Titel es sind, siehst du nach dem Freischalten."))
        };
    }

    /// <summary>Unlocks a title for everybody; the unguessable code is the permission, no sign-in needed.</summary>
    [HttpPost("u/{code}")]
    [Produces("text/html")]
    public async Task<ContentResult> Unlock([FromRoute] string code, CancellationToken ct = default)
    {
        ApplyPrivacyHeaders();
        var result = await _releases.UnlockAsync(code, null, ct).ConfigureAwait(false);
        if (result.Value is null)
        {
            return UnknownUnlockCode();
        }

        var count = result.Value.TitleCount;
        if (result.Value.StillHidden)
        {
            return Unlocked(code, "Fast geschafft", count == 1
                ? "Diese Folge ist freigeschaltet. Sichtbar wird sie, sobald auch ihre Serie oder Staffel freigeschaltet ist."
                : $"{count} Titel sind freigeschaltet. Sichtbar werden sie, sobald auch ihre Serie oder Staffel freigeschaltet ist.");
        }

        return result.Value.AlreadyUnlocked
            ? Unlocked(code, "Schon freigeschaltet", AlreadyUnlocked)
            : Unlocked(code, "Freigeschaltet!", count == 1
                ? "Der Titel ist ab sofort für alle auf diesem Server sichtbar."
                : $"{count} Titel sind ab sofort für alle auf diesem Server sichtbar.");
    }

    private const string AlreadyUnlocked = "Diesen Code hat bereits jemand eingelöst. Was dahinter lag, steht allen zur Verfügung.";

    private ContentResult UnknownUnlockCode() => HtmlResult(StatusCodes.Status404NotFound, RenderHtml(
        _messages.GetPluginInfo(null).ServerName,
        "Code ungültig – SchildiConnect",
        "Code nicht gefunden",
        "Zu diesem Code gibt es keinen Titel. Vielleicht wurde er neu gesperrt und hat einen neuen QR-Code.",
        $"<a class=\"btn btn-secondary\" href=\"{HtmlEscape($"{GetPathBase()}/web/")}\">Zu Jellyfin Web</a>",
        "SchildiConnect"));

    private ContentResult Unlocked(string code, string heading, string subtitle)
    {
        return HtmlResult(StatusCodes.Status200OK, RenderHtml(
            _messages.GetPluginInfo(null).ServerName,
            $"{heading} – SchildiConnect",
            heading,
            subtitle,
            $"<a class=\"btn btn-primary\" href=\"{HtmlEscape(UnlockAppUri(code))}\">In Schildi öffnen</a>\n"
                + $"<a class=\"btn btn-secondary\" href=\"{HtmlEscape($"{GetPathBase()}/web/")}\">Zu Jellyfin Web</a>",
            "SchildiConnect"));
    }

    private string UnlockAppUri(string code)
    {
        var serverId = _messages.GetPluginInfo(null).ServerId;
        return $"schildi://unlock/{Uri.EscapeDataString(code)}"
            + (string.IsNullOrEmpty(serverId) ? string.Empty : $"?serverId={Uri.EscapeDataString(serverId)}");
    }

    // Both parts of the URI are percent-encoded, so it can neither leave the attribute nor the script.
    // An iPad calls itself a Macintosh.
    private string UnlockButtons(string code) =>
        $"<a class=\"btn btn-primary\" id=\"app\" href=\"{HtmlEscape(UnlockAppUri(code))}\">In Schildi freischalten</a>\n"
            + "<form method=\"post\"><button class=\"btn btn-secondary\" type=\"submit\">Ohne App für alle freischalten</button></form>\n"
            + "<script>if (/iPhone|iPad|Macintosh/.test(navigator.userAgent)) location.href = document.getElementById(\"app\").href;</script>";

    private void ApplyPrivacyHeaders()
    {
        if (Response?.Headers is not null)
        {
            Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
            Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        }
    }

    private string GetPathBase() =>
        HttpContext?.Request.PathBase.HasValue == true
            ? HttpContext.Request.PathBase.Value!.TrimEnd('/')
            : string.Empty;

    private static ContentResult HtmlResult(int statusCode, string html) => new()
    {
        StatusCode = statusCode,
        ContentType = "text/html; charset=utf-8",
        Content = html
    };

    private static string RenderHtml(string serverName, string pageTitle, string heading, string subtitle, string actionButtonsHtml, string footnote) =>
        HtmlTemplate.Value
            .Replace("{{SERVER_NAME}}", HtmlEscape(serverName), StringComparison.Ordinal)
            .Replace("{{PAGE_TITLE}}", HtmlEscape(pageTitle), StringComparison.Ordinal)
            .Replace("{{HEADING}}", HtmlEscape(heading), StringComparison.Ordinal)
            .Replace("{{SUBTITLE}}", HtmlEscape(subtitle), StringComparison.Ordinal)
            .Replace("{{ACTION_BUTTONS}}", actionButtonsHtml, StringComparison.Ordinal)
            .Replace("{{FOOTNOTE}}", HtmlEscape(footnote), StringComparison.Ordinal);

    private static string HtmlEscape(string value) =>
        new StringBuilder(value.Length)
            .Append(value)
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&#39;")
            .ToString();

    private static string LoadEmbeddedTemplate()
    {
        var assembly = Assembly.GetExecutingAssembly();
        const string name = "Jellyfin.Plugin.SchildiConnect.Web.bridge.html";
        using var stream = assembly.GetManifestResourceStream(name);
        if (stream is null)
        {
            return "<!doctype html><html><body><h1>{{HEADING}}</h1><p>{{SUBTITLE}}</p>{{ACTION_BUTTONS}}</body></html>";
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
