using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiSocial.Configuration;
using Jellyfin.Plugin.SchildiSocial.Models;
using Jellyfin.Plugin.SchildiSocial.Storage;

namespace Jellyfin.Plugin.SchildiSocial.Services;

/// <summary>Shared user, privacy, and reaction mapping helpers for SchildiSocial.</summary>
internal static class SocialHelper
{
    public readonly record struct EffectiveShareFlags(bool Favorites, bool Likes, bool Dislikes)
    {
        public bool ShareAny => Favorites || Likes || Dislikes;
    }

    public static bool IsAdmin(User user) => user.HasPermission(PermissionKind.IsAdministrator);

    public static bool IsDisabled(User user) => user.HasPermission(PermissionKind.IsDisabled);

    public static bool IsHidden(User user) => user.HasPermission(PermissionKind.IsHidden);

    public static SocialUserDto ToUserDto(User? user, Guid fallbackId) => new()
    {
        UserId = user?.Id ?? fallbackId,
        UserName = user?.Username ?? "Unbekannt",
        PrimaryImageTag = user?.ProfileImage is not null ? user.Id.ToString("N")[..8] : null
    };

    public static IEnumerable<User> GetEligibleUsers(
        IEnumerable<User> allUsers,
        User currentUser,
        bool includeSelf,
        PluginConfiguration cfg)
    {
        foreach (var u in allUsers)
        {
            if (!includeSelf && u.Id == currentUser.Id) continue;
            if (IsDisabled(u)) continue;
            if (cfg.ExcludeHiddenUsers && IsHidden(u) && u.Id != currentUser.Id) continue;
            yield return u;
        }
    }

    public static EffectiveShareFlags ResolveShareFlags(
        Guid userId,
        IReadOnlyDictionary<Guid, UserSocialPreferencesRecord> prefs,
        PluginConfiguration cfg)
    {
        if (!cfg.AllowUserPrivacyOverrides || !prefs.TryGetValue(userId, out var saved))
        {
            return new EffectiveShareFlags(cfg.ShareFavoritesByDefault, cfg.ShareLikesByDefault, cfg.ShareDislikesByDefault);
        }

        return new EffectiveShareFlags(
            saved.ShareFavorites ?? cfg.ShareFavoritesByDefault,
            saved.ShareLikes ?? cfg.ShareLikesByDefault,
            saved.ShareDislikes ?? cfg.ShareDislikesByDefault);
    }

    public static string? NormalizeText(string? raw, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }
}
