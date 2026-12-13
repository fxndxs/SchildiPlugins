using Jellyfin.Plugin.SchildiMessage.Models;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiMessage.Services;

/// <summary>
/// Dispatches optional live notifications to active Jellyfin client sessions when a recommendation is delivered.
/// </summary>
public interface ILiveNotificationDispatcher
{
    /// <summary>
    /// Sends a native Jellyfin <c>DisplayMessage</c> general command to active sessions of the recipient.
    /// </summary>
    Task NotifyRecommendationAsync(
        DirectMessageDto message,
        CancellationToken cancellationToken);
}

/// <summary>
/// Native Jellyfin <see cref="ISessionManager"/> dispatcher that sends standard <see cref="GeneralCommandType.DisplayMessage"/>
/// commands (compatible with Jellyfin Web, Swiftfin, and Schildi clients while carrying structured Schildi metadata).
/// </summary>
public sealed class SessionNotificationDispatcher : ILiveNotificationDispatcher
{
    private const int DefaultTimeoutMs = 7000;

    private readonly ISessionManager _sessionManager;
    private readonly ILogger<SessionNotificationDispatcher> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionNotificationDispatcher"/> class.
    /// </summary>
    public SessionNotificationDispatcher(
        ISessionManager sessionManager,
        ILogger<SessionNotificationDispatcher> logger)
    {
        _sessionManager = sessionManager;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task NotifyRecommendationAsync(
        DirectMessageDto message,
        CancellationToken cancellationToken)
    {
        var recipientSessions = _sessionManager.Sessions
            .Where(s => s is not null && s.IsActive && s.UserId == message.Recipient.UserId && !string.IsNullOrEmpty(s.Id))
            .ToList();

        if (recipientSessions.Count == 0)
        {
            return;
        }

        var header = $"Empfehlung von {message.Sender.UserName}";
        var itemTitle = FormatItemTitle(message.Item);
        var bodyText = string.IsNullOrWhiteSpace(message.Text)
            ? $"„{itemTitle}“"
            : message.IsSpoiler
                ? $"„{itemTitle}“ (Hinweis mit Spoiler)"
                : $"„{itemTitle}“ – {message.Text}";

        var command = new GeneralCommand
        {
            Name = GeneralCommandType.DisplayMessage,
            ControllingUserId = message.Sender.UserId
        };

        command.Arguments["Header"] = header;
        command.Arguments["Text"] = bodyText;
        command.Arguments["TimeoutMs"] = DefaultTimeoutMs.ToString(System.Globalization.CultureInfo.InvariantCulture);
        command.Arguments["SchildiMessageId"] = message.Id.ToString("N");
        command.Arguments["SchildiItemId"] = message.ItemId.ToString("N");
        command.Arguments["SchildiSenderUserId"] = message.Sender.UserId.ToString("N");
        command.Arguments["SchildiSenderName"] = message.Sender.UserName;

        if (!string.IsNullOrEmpty(message.Sender.PrimaryImageTag))
        {
            command.Arguments["SchildiSenderImageTag"] = message.Sender.PrimaryImageTag;
        }

        if (message.StartPositionTicks is > 0)
        {
            command.Arguments["SchildiStartPositionTicks"] = message.StartPositionTicks.Value
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        foreach (var session in recipientSessions)
        {
            try
            {
                await _sessionManager
                    .SendGeneralCommand(string.Empty, session.Id, command, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogDebug(
                    ex,
                    "Could not push SchildiMessage live notification to session {SessionId} for user {UserId}.",
                    session.Id,
                    message.Recipient.UserId);
            }
        }
    }

    private static string FormatItemTitle(SharedItemSummaryDto item)
    {
        if (!string.IsNullOrWhiteSpace(item.SeriesName)
            && item.SeasonNumber.HasValue
            && item.EpisodeNumber.HasValue)
        {
            return $"{item.SeriesName} S{item.SeasonNumber.Value}E{item.EpisodeNumber.Value} · {item.Name}";
        }

        if (!string.IsNullOrWhiteSpace(item.SeriesName) && !string.Equals(item.SeriesName, item.Name, StringComparison.OrdinalIgnoreCase))
        {
            return $"{item.SeriesName} · {item.Name}";
        }

        return item.Name;
    }
}
