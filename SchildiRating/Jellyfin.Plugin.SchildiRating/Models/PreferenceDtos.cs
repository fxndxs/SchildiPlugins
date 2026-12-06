namespace Jellyfin.Plugin.SchildiRating.Models;

/// <summary>
/// Effective sharing preferences for the requesting Jellyfin user.
/// </summary>
public sealed class UserSocialPreferencesDto
{
    /// <summary>
    /// Gets or sets a value indicating whether this user's native favorites are shared with other users.
    /// </summary>
    public bool ShareFavorites { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this user's native likes (<c>Likes == true</c>) are shared with other users.
    /// </summary>
    public bool ShareLikes { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this user's native dislikes (<c>Likes == false</c>) are shared with other users.
    /// </summary>
    public bool ShareDislikes { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the server allows the user to modify these preferences.
    /// </summary>
    public bool CanOverride { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user currently has no custom overrides and uses server defaults.
    /// </summary>
    public bool UsingServerDefaults { get; set; }
}

/// <summary>
/// Request payload to update the requesting user's sharing preferences.
/// Set a property to <c>null</c> to revert that flag back to the server default.
/// </summary>
public sealed class UpdateUserSocialPreferencesRequestDto
{
    /// <summary>
    /// Gets or sets whether to share native favorites, or <c>null</c> to use the server default.
    /// </summary>
    public bool? ShareFavorites { get; set; }

    /// <summary>
    /// Gets or sets whether to share native likes, or <c>null</c> to use the server default.
    /// </summary>
    public bool? ShareLikes { get; set; }

    /// <summary>
    /// Gets or sets whether to share native dislikes, or <c>null</c> to use the server default.
    /// </summary>
    public bool? ShareDislikes { get; set; }
}
