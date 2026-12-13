namespace Jellyfin.Plugin.SchildiSocial.Models;

/// <summary>Effective privacy preferences for SchildiSocial.</summary>
public sealed class SocialPreferencesDto
{
    /// <summary>Gets or sets whether favorites are shared.</summary>
    public bool ShareFavorites { get; set; }

    /// <summary>Gets or sets whether likes are shared.</summary>
    public bool ShareLikes { get; set; }

    /// <summary>Gets or sets whether dislikes are shared.</summary>
    public bool ShareDislikes { get; set; }

    /// <summary>Gets or sets whether user overrides are allowed.</summary>
    public bool CanOverride { get; set; }

    /// <summary>Gets or sets whether server defaults are currently used.</summary>
    public bool UsingServerDefaults { get; set; }
}

/// <summary>Payload for <c>PUT /SchildiSocial/Preferences</c>.</summary>
public sealed class UpdateSocialPreferencesRequest
{
    /// <summary>Gets or sets explicit favorite-sharing override (null = default).</summary>
    public bool? ShareFavorites { get; set; }

    /// <summary>Gets or sets explicit like-sharing override (null = default).</summary>
    public bool? ShareLikes { get; set; }

    /// <summary>Gets or sets explicit dislike-sharing override (null = default).</summary>
    public bool? ShareDislikes { get; set; }
}

/// <summary>Operation outcome status.</summary>
public enum SocialOperationStatus
{
    /// <summary>Succeeded.</summary>
    Ok,

    /// <summary>Invalid input.</summary>
    BadRequest,

    /// <summary>Permission denied or feature disabled.</summary>
    Forbidden,

    /// <summary>Entity not found.</summary>
    NotFound
}

/// <summary>Typed service result.</summary>
public sealed class SocialOperationResult<T>
{
    private SocialOperationResult(SocialOperationStatus status, T? value, string? error)
    {
        Status = status;
        Value = value;
        Error = error;
    }

    /// <summary>Gets outcome status.</summary>
    public SocialOperationStatus Status { get; }

    /// <summary>Gets result value.</summary>
    public T? Value { get; }

    /// <summary>Gets error message.</summary>
    public string? Error { get; }

    /// <summary>Creates 200 OK result.</summary>
    public static SocialOperationResult<T> Ok(T value) => new(SocialOperationStatus.Ok, value, null);

    /// <summary>Creates 400 BadRequest result.</summary>
    public static SocialOperationResult<T> BadRequest(string error) => new(SocialOperationStatus.BadRequest, default, error);

    /// <summary>Creates 403 Forbidden result.</summary>
    public static SocialOperationResult<T> Forbidden(string error) => new(SocialOperationStatus.Forbidden, default, error);

    /// <summary>Creates 404 NotFound result.</summary>
    public static SocialOperationResult<T> NotFound(string error) => new(SocialOperationStatus.NotFound, default, error);
}
