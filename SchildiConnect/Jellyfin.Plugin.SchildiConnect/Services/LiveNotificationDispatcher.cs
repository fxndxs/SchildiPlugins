using System.Globalization;
using System.Text;
using Jellyfin.Plugin.SchildiConnect.Models;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiConnect.Services;

/// <summary>Dispatches native <see cref="ISessionManager"/> live notifications and optional webhook alerts.</summary>
public interface ILiveNotificationDispatcher
{
    /// <summary>Notifies recipient sessions of a direct media recommendation.</summary>
    Task NotifyRecommendationAsync(DirectMessageDto message, CancellationToken ct);

    /// <summary>Notifies a target user with a generic SchildiConnect live banner payload.</summary>
    Task NotifyUserAsync(
        Guid recipientUserId,
        Guid controllingUserId,
        string header,
        string text,
        IReadOnlyDictionary<string, string>? metadata,
        CancellationToken ct);

    /// <summary>Sends an optional HTTP POST notification to a configured webhook/ntfy URL.</summary>
    Task SendWebhookAsync(string webhookUrl, string title, string message, CancellationToken ct);
}

/// <summary>Native Jellyfin <see cref="ISessionManager"/> dispatcher with optional HttpClient webhook support.</summary>
public sealed class SessionNotificationDispatcher : ILiveNotificationDispatcher
{
    private const int DefaultTimeoutMs = 7000;
    private static readonly HttpClient WebhookClient = new() { Timeout = TimeSpan.FromSeconds(5) };

    private readonly ISessionManager _sessionManager;
    private readonly ILogger<SessionNotificationDispatcher> _logger;

    /// <summary>Initializes a new instance of <see cref="SessionNotificationDispatcher"/>.</summary>
    public SessionNotificationDispatcher(
        ISessionManager sessionManager,
        ILogger<SessionNotificationDispatcher> logger)
    {
        _sessionManager = sessionManager;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task NotifyRecommendationAsync(DirectMessageDto message, CancellationToken ct)
    {
        var itemTitle = ConnectHelper.FormatItemTitle(message.Item);
        var body = string.IsNullOrWhiteSpace(message.Text)
            ? $"„{itemTitle}“"
            : message.IsSpoiler
                ? $"„{itemTitle}“ (Hinweis mit Spoiler)"
                : $"„{itemTitle}“ – {message.Text}";

        var meta = new Dictionary<string, string>
        {
            ["SchildiConnectKind"] = "Recommendation",
            ["SchildiMessageId"] = message.Id.ToString("N"),
            ["SchildiItemId"] = message.ItemId.ToString("N"),
            ["SchildiSenderUserId"] = message.Sender.UserId.ToString("N"),
            ["SchildiSenderName"] = message.Sender.UserName
        };

        if (!string.IsNullOrEmpty(message.Sender.PrimaryImageTag))
        {
            meta["SchildiSenderImageTag"] = message.Sender.PrimaryImageTag;
        }

        if (message.StartPositionTicks is > 0)
        {
            meta["SchildiStartPositionTicks"] = message.StartPositionTicks.Value.ToString(CultureInfo.InvariantCulture);
        }

        return NotifyUserAsync(
            message.Recipient.UserId,
            message.Sender.UserId,
            $"Empfehlung von {message.Sender.UserName}",
            body,
            meta,
            ct);
    }

    /// <inheritdoc />
    public async Task NotifyUserAsync(
        Guid recipientUserId,
        Guid controllingUserId,
        string header,
        string text,
        IReadOnlyDictionary<string, string>? metadata,
        CancellationToken ct)
    {
        var sessions = _sessionManager.Sessions
            .Where(s => s is not null && s.IsActive && s.UserId == recipientUserId && !string.IsNullOrEmpty(s.Id))
            .ToList();

        if (sessions.Count == 0)
        {
            return;
        }

        var command = new GeneralCommand
        {
            Name = GeneralCommandType.DisplayMessage,
            ControllingUserId = controllingUserId
        };
        command.Arguments["Header"] = header;
        command.Arguments["Text"] = text;
        command.Arguments["TimeoutMs"] = DefaultTimeoutMs.ToString(CultureInfo.InvariantCulture);

        if (metadata is not null)
        {
            foreach (var kvp in metadata)
            {
                command.Arguments[kvp.Key] = kvp.Value;
            }
        }

        foreach (var session in sessions)
        {
            try
            {
                await _sessionManager.SendGeneralCommand(string.Empty, session.Id, command, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogDebug(ex, "Could not push SchildiConnect notification to session {SessionId}.", session.Id);
            }
        }
    }

    /// <inheritdoc />
    public async Task SendWebhookAsync(string webhookUrl, string title, string message, CancellationToken ct)
    {
        if (!Uri.TryCreate(webhookUrl, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, uri)
            {
                Content = new StringContent(message, Encoding.UTF8, "text/plain")
            };
            request.Headers.TryAddWithoutValidation("Title", title);
            using var _ = await WebhookClient.SendAsync(request, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "Release radar webhook delivery failed for {Url}.", webhookUrl);
        }
    }
}
