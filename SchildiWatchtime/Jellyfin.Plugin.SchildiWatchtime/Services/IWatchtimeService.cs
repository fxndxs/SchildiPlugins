using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiWatchtime.Models;

namespace Jellyfin.Plugin.SchildiWatchtime.Services;

/// <summary>
/// Outcome status for SchildiWatchtime service operations.
/// </summary>
public enum WatchtimeOperationStatus
{
    /// <summary>
    /// Operation succeeded.
    /// </summary>
    Ok,

    /// <summary>
    /// Requested resource (e.g. user) was not found.
    /// </summary>
    NotFound,

    /// <summary>
    /// Caller lacks permission to perform this operation.
    /// </summary>
    Forbidden,

    /// <summary>
    /// Request parameters were invalid.
    /// </summary>
    BadRequest
}

/// <summary>
/// Wraps a service operation result with an explicit status and optional error message.
/// </summary>
/// <typeparam name="T">Payload type on success.</typeparam>
public sealed class WatchtimeOperationResult<T>
{
    private WatchtimeOperationResult(WatchtimeOperationStatus status, T? value, string? errorMessage)
    {
        Status = status;
        Value = value;
        ErrorMessage = errorMessage;
    }

    /// <summary>
    /// Gets the operation status.
    /// </summary>
    public WatchtimeOperationStatus Status { get; }

    /// <summary>
    /// Gets the payload when <see cref="Status"/> is <see cref="WatchtimeOperationStatus.Ok"/>.
    /// </summary>
    public T? Value { get; }

    /// <summary>
    /// Gets an error description when the operation failed.
    /// </summary>
    public string? ErrorMessage { get; }

    /// <summary>
    /// Creates a successful result.
    /// </summary>
    public static WatchtimeOperationResult<T> Ok(T value) => new(WatchtimeOperationStatus.Ok, value, null);

    /// <summary>
    /// Creates a not-found result.
    /// </summary>
    public static WatchtimeOperationResult<T> NotFound(string errorMessage) => new(WatchtimeOperationStatus.NotFound, default, errorMessage);

    /// <summary>
    /// Creates a forbidden result.
    /// </summary>
    public static WatchtimeOperationResult<T> Forbidden(string errorMessage) => new(WatchtimeOperationStatus.Forbidden, default, errorMessage);

    /// <summary>
    /// Creates a bad-request result.
    /// </summary>
    public static WatchtimeOperationResult<T> BadRequest(string errorMessage) => new(WatchtimeOperationStatus.BadRequest, default, errorMessage);
}

/// <summary>
/// Business logic service for SchildiWatchtime screen time reports, top items, history, and privacy preferences.
/// </summary>
public interface IWatchtimeService
{
    /// <summary>
    /// Returns plugin version and active feature flags for client auto-discovery.
    /// </summary>
    /// <returns>Plugin metadata DTO.</returns>
    WatchtimePluginInfoDto GetPluginInfo();

    /// <summary>
    /// Generates a screen time report for <paramref name="targetUserId"/> (or <paramref name="currentUser"/> when null).
    /// Non-admin users may only request their own data.
    /// </summary>
    Task<WatchtimeOperationResult<WatchtimeReportDto>> GetReportAsync(
        User currentUser,
        Guid? targetUserId,
        int? days,
        DateOnly? fromDate,
        DateOnly? toDate,
        IReadOnlyList<BaseItemKind>? includeItemTypes,
        string? timeZone,
        int? utcOffsetMinutes,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns top-watched items (with optional episode→series and audio→album rollup) strictly filtered to items visible to <paramref name="currentUser"/>.
    /// </summary>
    Task<WatchtimeOperationResult<IReadOnlyList<WatchtimeTopItemDto>>> GetTopItemsAsync(
        User currentUser,
        Guid? targetUserId,
        int days,
        int limit,
        IReadOnlyList<BaseItemKind>? includeItemTypes,
        bool rollupSeries,
        bool rollupAlbums,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns paginated playback history strictly filtered to items visible to <paramref name="currentUser"/>.
    /// </summary>
    Task<WatchtimeOperationResult<WatchtimeHistoryResponseDto>> GetHistoryAsync(
        User currentUser,
        Guid? targetUserId,
        int startIndex,
        int limit,
        int? days,
        IReadOnlyList<BaseItemKind>? includeItemTypes,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the requesting user's effective watch time tracking preference.
    /// </summary>
    Task<UserWatchtimePreferencesDto> GetUserPreferencesAsync(
        User currentUser,
        CancellationToken cancellationToken);

    /// <summary>
    /// Updates the requesting user's watch time tracking preference (if allowed by the server administrator).
    /// </summary>
    Task<WatchtimeOperationResult<UserWatchtimePreferencesDto>> UpdateUserPreferencesAsync(
        User currentUser,
        UpdateUserWatchtimePreferencesRequestDto request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Clears watch time history for the requesting user (or any user when called by an administrator).
    /// </summary>
    Task<WatchtimeOperationResult<WatchtimeClearResultDto>> ClearHistoryAsync(
        User currentUser,
        Guid? targetUserId,
        bool onlyBackfill,
        CancellationToken cancellationToken);
}
