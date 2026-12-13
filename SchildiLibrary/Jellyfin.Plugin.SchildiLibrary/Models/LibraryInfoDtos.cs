namespace Jellyfin.Plugin.SchildiLibrary.Models;

/// <summary>Capabilities and limits exposed via <c>GET /SchildiLibrary/Info</c>.</summary>
public sealed class LibraryPluginInfoDto
{
    /// <summary>Gets or sets the plugin display name.</summary>
    public string PluginName { get; set; } = "SchildiLibrary";

    /// <summary>Gets or sets the semantic plugin version.</summary>
    public string Version { get; set; } = "1.0.0";

    /// <summary>Gets or sets whether dedicated watchlists are enabled.</summary>
    public bool WatchlistEnabled { get; set; }

    /// <summary>Gets or sets whether watched items are auto-removed from watchlists.</summary>
    public bool AutoRemovePlayedFromWatchlist { get; set; }

    /// <summary>Gets or sets whether timelines &amp; custom/collaborative lists are enabled.</summary>
    public bool ListsEnabled { get; set; }

    /// <summary>Gets or sets whether dynamic smart lists are enabled.</summary>
    public bool SmartListsEnabled { get; set; }

    /// <summary>Gets or sets whether SchildiBooks highlight sync &amp; export are enabled.</summary>
    public bool BookSyncEnabled { get; set; }

    /// <summary>Gets or sets whether cross-device profile namespace sync is enabled.</summary>
    public bool ProfileSyncEnabled { get; set; }

    /// <summary>Gets or sets max lists per user.</summary>
    public int MaxListsPerUser { get; set; }

    /// <summary>Gets or sets max entries per list.</summary>
    public int MaxEntriesPerList { get; set; }
}

/// <summary>Operation outcome classification.</summary>
public enum LibraryOperationStatus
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
public sealed class LibraryOperationResult<T>
{
    private LibraryOperationResult(LibraryOperationStatus status, T? value, string? error)
    {
        Status = status;
        Value = value;
        Error = error;
    }

    /// <summary>Gets status.</summary>
    public LibraryOperationStatus Status { get; }

    /// <summary>Gets value.</summary>
    public T? Value { get; }

    /// <summary>Gets error detail.</summary>
    public string? Error { get; }

    /// <summary>Creates OK result.</summary>
    public static LibraryOperationResult<T> Ok(T value) => new(LibraryOperationStatus.Ok, value, null);

    /// <summary>Creates 400 BadRequest result.</summary>
    public static LibraryOperationResult<T> BadRequest(string error) => new(LibraryOperationStatus.BadRequest, default, error);

    /// <summary>Creates 403 Forbidden result.</summary>
    public static LibraryOperationResult<T> Forbidden(string error) => new(LibraryOperationStatus.Forbidden, default, error);

    /// <summary>Creates 404 NotFound result.</summary>
    public static LibraryOperationResult<T> NotFound(string error) => new(LibraryOperationStatus.NotFound, default, error);
}
