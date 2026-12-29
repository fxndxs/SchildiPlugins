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
                word: "Vorbei"));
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
            "Jemand empfiehlt dir einen Titel. Öffne ihn in Schildi oder im Browser.",
            buttons,
            "Welcher Titel es ist, siehst du nach der Anmeldung.",
            word: "Tipp"));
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
                word: "Vorbei"));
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
            "Was zur Wahl steht, siehst du nach der Anmeldung.",
            word: "Wahl"));
    }

    /// <summary>
    /// Renders the page behind a locked title's QR code. Never unlocks: messengers and mail scanners open links on their own
    /// to build a preview. Codes that should go straight to Schildi hold a <c>schildi://</c> address instead (the app offers
    /// both), so this page does not forward: without the app Safari would only show an error.
    /// </summary>
    [HttpGet("u/{code}")]
    [Produces("text/html")]
    public async Task<ContentResult> OpenUnlock([FromRoute] string code, CancellationToken ct = default)
    {
        ApplyPrivacyHeaders();
        var count = await _releases.CountLockedAsync(code, ct).ConfigureAwait(false);
        if (count is null)
        {
            return UnknownUnlockCode();
        }

        if (count == 0)
        {
            return Unlocked(code, "Schon freigeschaltet", AlreadyUnlocked, "Entwertet");
        }

        return HtmlResult(StatusCodes.Status200OK, RenderHtml(
            _messages.GetPluginInfo(null).ServerName,
            "Freischalten – SchildiConnect",
            count == 1 ? "Hier wartet ein neuer Titel" : $"Hier warten {count} neue Titel",
            "Mit einem Tipp geht der Vorhang auf, für alle auf diesem Server.",
            "<form method=\"post\"><button class=\"btn btn-primary\" type=\"submit\">Für alle freischalten</button></form>\n"
                + $"<a class=\"btn btn-secondary\" id=\"app\" href=\"{HtmlEscape(UnlockAppUri(code))}\">In Schildi freischalten</a>",
            number: code,
            fieldsHtml: "<dl><div><dt>Titel</dt><dd><span class=\"bar\" role=\"img\" aria-label=\"noch geheim\"></span></dd></div>"
                + $"<div><dt>Anzahl</dt><dd>{count}</dd></div>"
                + "<div class=\"wide\"><dt>Platz</dt><dd>frei wählbar</dd></div><div class=\"wide\"><dt>Beginn</dt><dd>sofort</dd></div></dl>"));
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
            return Unlocked(code, "Fast geschafft", stamp: string.Empty, subtitle: count == 1
                ? "Diese Folge ist freigeschaltet. Sichtbar wird sie, sobald auch ihre Serie oder Staffel freigeschaltet ist."
                : $"{count} Titel sind freigeschaltet. Sichtbar werden sie, sobald auch ihre Serie oder Staffel freigeschaltet ist.");
        }

        return result.Value.AlreadyUnlocked
            ? Unlocked(code, "Schon freigeschaltet", AlreadyUnlocked, "Entwertet")
            : Unlocked(code, "Vorhang auf!", stamp: "Freigeschaltet", subtitle: count == 1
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
        word: "Nanu?"));

    private ContentResult Unlocked(string code, string heading, string subtitle, string stamp)
    {
        return HtmlResult(StatusCodes.Status200OK, RenderHtml(
            _messages.GetPluginInfo(null).ServerName,
            $"{heading} – SchildiConnect",
            heading,
            subtitle,
            $"<a class=\"btn btn-primary\" id=\"app\" href=\"{HtmlEscape(UnlockAppUri(code))}\">In Schildi ansehen</a>\n"
                + $"<a class=\"btn btn-secondary\" href=\"{HtmlEscape($"{GetPathBase()}/web/")}\">Zu Jellyfin Web</a>",
            number: code,
            stamp: stamp));
    }

    private string UnlockAppUri(string code)
    {
        var serverId = _messages.GetPluginInfo(null).ServerId;
        return $"schildi://unlock/{Uri.EscapeDataString(code)}"
            + (string.IsNullOrEmpty(serverId) ? string.Empty : $"?serverId={Uri.EscapeDataString(serverId)}");
    }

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

    // word: set across the whole ticket, best at four to seven letters. stamp: red, across the ticket; the curtain opens with it.
    private static string RenderHtml(
        string serverName,
        string pageTitle,
        string heading,
        string subtitle,
        string actionButtonsHtml,
        string footnote = "",
        string word = "Einlass",
        string number = "",
        string fieldsHtml = "",
        string stamp = "") =>
        HtmlTemplate.Value
            .Replace("{{STATE}}", stamp.Length > 0 ? "open" : string.Empty, StringComparison.Ordinal)
            .Replace("{{WORD}}", HtmlEscape(word.ToUpperInvariant()), StringComparison.Ordinal)
            .Replace("{{NUMBER}}", number.Length == 0 ? string.Empty : $"Nr. {HtmlEscape(number)}", StringComparison.Ordinal)
            .Replace("{{STAMP}}", HtmlEscape(stamp), StringComparison.Ordinal)
            .Replace("{{FIELDS}}", fieldsHtml, StringComparison.Ordinal)
            .Replace("{{PAGE_TITLE}}", HtmlEscape(pageTitle), StringComparison.Ordinal)
            .Replace("{{HEADING}}", HtmlEscape(heading), StringComparison.Ordinal)
            .Replace("{{SUBTITLE}}", HtmlEscape(subtitle), StringComparison.Ordinal)
            .Replace("{{ACTION_BUTTONS}}", actionButtonsHtml, StringComparison.Ordinal)
            .Replace("{{FOOTNOTE}}", HtmlEscape(footnote), StringComparison.Ordinal)
            .Replace("{{SERVER_NAME}}", HtmlEscape(serverName), StringComparison.Ordinal);

    private static string HtmlEscape(string value) =>
        new StringBuilder(value.Length)
            .Append(value)
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&#39;")
            .ToString();

    // One file with its font inside: the server may have no way to the internet, and nobody else should learn who scans.
    private static string LoadEmbeddedTemplate() =>
        Encoding.UTF8.GetString(LoadResource("bridge.html"))
            .Replace("{{FONT}}", Convert.ToBase64String(LoadResource("Rokkitt.woff2")), StringComparison.Ordinal);

    private static byte[] LoadResource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Jellyfin.Plugin.SchildiConnect.Web.{name}")
            ?? throw new InvalidOperationException($"Embedded resource {name} is missing.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
