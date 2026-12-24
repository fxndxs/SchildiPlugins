using System.Security.Cryptography;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiConnect.Configuration;
using Jellyfin.Plugin.SchildiConnect.Models;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiConnect.Services;

/// <summary>Shared, Jellyfin 12.4/13-safe helper methods for user/item mapping and short codes.</summary>
internal static class ConnectHelper
{
    private const string CodeAlphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz";

    public static bool IsAdmin(User user) => user.HasPermission(PermissionKind.IsAdministrator);

    /// <summary>Whether the user sees locked titles and may lock and unlock them: administrators and those selected in the settings.</summary>
    public static bool MayManageReleases(User user, PluginConfiguration config) =>
        IsAdmin(user) || config.ReleaseManagerUserIds.Contains(user.Id);

    public static bool IsDisabled(User user) => user.HasPermission(PermissionKind.IsDisabled);

    public static bool IsHidden(User user) => user.HasPermission(PermissionKind.IsHidden);

    public static ConnectUserDto ToUserDto(User? user, Guid fallbackId) => new()
    {
        UserId = user?.Id ?? fallbackId,
        UserName = user?.Username ?? "Unbekannt",
        PrimaryImageTag = user?.ProfileImage is not null ? user.Id.ToString("N")[..8] : null
    };

    public static SharedItemSummaryDto ToItemSummary(BaseItem? item, Guid fallbackId)
    {
        if (item is null)
        {
            return new SharedItemSummaryDto
            {
                ItemId = fallbackId,
                Name = "Unbekannter Titel",
                ItemType = "Unknown"
            };
        }

        var summary = new SharedItemSummaryDto
        {
            ItemId = item.Id,
            Name = item.Name ?? string.Empty,
            ItemType = item.GetBaseItemKind().ToString(),
            ProductionYear = item.ProductionYear,
            RunTimeTicks = item.RunTimeTicks
        };

        if (item is Episode ep)
        {
            summary.SeriesName = ep.SeriesName;
            summary.SeriesId = ep.SeriesId == Guid.Empty ? null : ep.SeriesId;
            summary.SeasonNumber = ep.ParentIndexNumber;
            summary.EpisodeNumber = ep.IndexNumber;
        }
        else if (item is Season season)
        {
            summary.SeriesName = season.SeriesName;
            summary.SeriesId = season.SeriesId == Guid.Empty ? null : season.SeriesId;
            summary.SeasonNumber = season.IndexNumber;
        }

        return summary;
    }

    public static string? NormalizeOptionalText(string? raw, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }

    public static string GenerateShortCode(int length = 10)
    {
        Span<char> chars = stackalloc char[length];
        for (var i = 0; i < length; i++)
        {
            chars[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        }

        return new string(chars);
    }

    public static BaseItem? GetAccessibleItem(ILibraryManager libraryManager, Guid itemId, User user)
    {
        if (itemId == Guid.Empty)
        {
            return null;
        }

        return libraryManager.GetItemById<BaseItem>(itemId, user);
    }

    public static string FormatItemTitle(SharedItemSummaryDto item)
    {
        if (!string.IsNullOrWhiteSpace(item.SeriesName) && item.SeasonNumber.HasValue && item.EpisodeNumber.HasValue)
        {
            return $"{item.SeriesName} S{item.SeasonNumber.Value}E{item.EpisodeNumber.Value} · {item.Name}";
        }

        if (!string.IsNullOrWhiteSpace(item.SeriesName)
            && !string.Equals(item.SeriesName, item.Name, StringComparison.OrdinalIgnoreCase))
        {
            return $"{item.SeriesName} · {item.Name}";
        }

        return item.Name;
    }
}
