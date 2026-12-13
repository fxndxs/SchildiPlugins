using System.Net;
using System.Reflection;
using System.Text;
using Jellyfin.Plugin.SchildiMessage.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiMessage.Controllers;

/// <summary>
/// Anonymous, privacy-preserving HTML bridge (<c>GET /SchildiMessage/s/{code}</c>) for short share links and QR codes.
/// Never leaks private item titles, posters, senders, or notes to unauthenticated visitors.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("SchildiMessage")]
public sealed class ShareBridgeController : ControllerBase
{
    private static readonly Lazy<string> HtmlTemplate = new(LoadEmbeddedTemplate);

    private readonly IMessageService _messageService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShareBridgeController"/> class.
    /// </summary>
    public ShareBridgeController(IMessageService messageService)
    {
        _messageService = messageService;
    }

    /// <summary>
    /// Renders the mobile-friendly bridge page offering "In Schildi öffnen" and "In Jellyfin Web öffnen".
    /// </summary>
    /// <param name="code">Short share link code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>HTML landing page or 404 when unknown/expired.</returns>
    [HttpGet("s/{code}")]
    [Produces("text/html")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ContentResult> OpenShareBridge(
        [FromRoute] string code,
        CancellationToken cancellationToken = default)
    {
        if (Response?.Headers is not null)
        {
            Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
            Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        }

        var bridge = await _messageService.GetShareBridgeAsync(code, cancellationToken).ConfigureAwait(false);
        var pathBase = HttpContext?.Request.PathBase.HasValue == true
            ? HttpContext.Request.PathBase.Value!.TrimEnd('/')
            : string.Empty;

        if (bridge is null)
        {
            var info = _messageService.GetPluginInfo();
            var notFoundHtml = RenderHtml(
                serverName: info.ServerName,
                pageTitle: "Link abgelaufen – SchildiMessage",
                heading: "Link nicht mehr verfügbar",
                subtitle: "Dieser geteilte Link ist abgelaufen, wurde widerrufen oder existiert nicht.",
                actionButtonsHtml: $"<a class=\"btn btn-secondary\" href=\"{HtmlEscape($"{pathBase}/web/")}\">Zu Jellyfin Web</a>",
                footnote: "SchildiMessage");

            return new ContentResult
            {
                StatusCode = StatusCodes.Status404NotFound,
                ContentType = "text/html; charset=utf-8",
                Content = notFoundHtml
            };
        }

        var encodedCode = Uri.EscapeDataString(bridge.Code);
        var encodedServerId = Uri.EscapeDataString(bridge.ServerId);

        var appUri = string.IsNullOrEmpty(bridge.ServerId)
            ? $"schildi://share/{encodedCode}"
            : $"schildi://share/{encodedCode}?serverId={encodedServerId}";

        var webUrl = string.IsNullOrEmpty(bridge.ServerId)
            ? $"{pathBase}/web/#/details?id={bridge.ItemId:N}"
            : $"{pathBase}/web/#/details?id={bridge.ItemId:N}&serverId={encodedServerId}";

        var buttonsHtml = new StringBuilder()
            .Append("<a class=\"btn btn-primary\" href=\"")
            .Append(HtmlEscape(appUri))
            .Append("\">In Schildi öffnen</a>\n            ")
            .Append("<a class=\"btn btn-secondary\" href=\"")
            .Append(HtmlEscape(webUrl))
            .Append("\">In Jellyfin Web öffnen</a>")
            .ToString();

        var html = RenderHtml(
            serverName: bridge.ServerName,
            pageTitle: $"Geteilter Inhalt – {bridge.ServerName}",
            heading: "Geteilter Inhalt",
            subtitle: "Öffne diesen Titel direkt in Schildi Player oder im Browser in Jellyfin Web.",
            actionButtonsHtml: buttonsHtml,
            footnote: "Erfordert eine Anmeldung auf diesem Jellyfin-Server. Titel und Notiz bleiben bis zum Login geschützt.");

        return new ContentResult
        {
            StatusCode = StatusCodes.Status200OK,
            ContentType = "text/html; charset=utf-8",
            Content = html
        };
    }

    private static string RenderHtml(
        string serverName,
        string pageTitle,
        string heading,
        string subtitle,
        string actionButtonsHtml,
        string footnote)
    {
        return HtmlTemplate.Value
            .Replace("{{PAGE_TITLE}}", HtmlEscape(pageTitle), StringComparison.Ordinal)
            .Replace("{{SERVER_NAME}}", HtmlEscape(serverName), StringComparison.Ordinal)
            .Replace("{{HEADING}}", HtmlEscape(heading), StringComparison.Ordinal)
            .Replace("{{SUBTITLE}}", HtmlEscape(subtitle), StringComparison.Ordinal)
            .Replace("{{ACTION_BUTTONS}}", actionButtonsHtml, StringComparison.Ordinal)
            .Replace("{{FOOTNOTE}}", HtmlEscape(footnote), StringComparison.Ordinal);
    }

    private static string HtmlEscape(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&#39;", StringComparison.Ordinal);
    }

    private static string LoadEmbeddedTemplate()
    {
        var assembly = Assembly.GetExecutingAssembly();
        const string resourceName = "Jellyfin.Plugin.SchildiMessage.Web.shareBridge.html";
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' not found.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
