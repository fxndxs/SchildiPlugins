using System.Globalization;
using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiWatchtime.Configuration;
using Jellyfin.Plugin.SchildiWatchtime.Models;
using Jellyfin.Plugin.SchildiWatchtime.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiWatchtime.Services;

/// <summary>
/// Implements SchildiWatchtime reports, top items, playback history, and privacy preferences
/// using Jellyfin's native user, library, and authorization managers.
/// </summary>
public sealed class WatchtimeService : IWatchtimeService
{
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IWatchtimeStore _store;
    private readonly IWatchtimePreferencesStore _preferencesStore;
    private readonly IWatchtimeConfigurationProvider _configProvider;
    private readonly ILiveWatchtimeProvider _liveWatchtimeProvider;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="WatchtimeService"/> class.
    /// </summary>
    public WatchtimeService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IWatchtimeStore store,
        IWatchtimePreferencesStore preferencesStore,
        IWatchtimeConfigurationProvider configProvider,
        ILiveWatchtimeProvider liveWatchtimeProvider)
        : this(userManager, libraryManager, store, preferencesStore, configProvider, liveWatchtimeProvider, TimeProvider.System)
    {
    }

    internal WatchtimeService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IWatchtimeStore store,
        IWatchtimePreferencesStore preferencesStore,
        IWatchtimeConfigurationProvider configProvider,
        ILiveWatchtimeProvider liveWatchtimeProvider,
        TimeProvider timeProvider)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _store = store;
        _preferencesStore = preferencesStore;
        _configProvider = configProvider;
        _liveWatchtimeProvider = liveWatchtimeProvider;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public WatchtimePluginInfoDto GetPluginInfo()
    {
        var config = _configProvider.Current;
        return new WatchtimePluginInfoDto
        {
            PluginName = "SchildiWatchtime",
            Version = _configProvider.PluginVersion,
            TrackingEnabled = config.EnableTracking,
            AllowUserPrivacyOverrides = config.AllowUserPrivacyOverrides,
            MaxRangeDays = config.GetEffectiveMaxRangeDays(),
            TrackAdditionalUsers = config.TrackAdditionalUsers
        };
    }

    /// <inheritdoc />
    public async Task<WatchtimeOperationResult<WatchtimeReportDto>> GetReportAsync(
        User currentUser,
        Guid? targetUserId,
        int? days,
        DateOnly? fromDate,
        DateOnly? toDate,
        IReadOnlyList<BaseItemKind>? includeItemTypes,
        string? timeZone,
        int? utcOffsetMinutes,
        CancellationToken cancellationToken)
    {
        var targetResolution = ResolveTargetUser(currentUser, targetUserId);
        if (targetResolution.Status != WatchtimeOperationStatus.Ok || targetResolution.Value is null)
        {
            return MapError<WatchtimeReportDto, User>(targetResolution);
        }

        if (!TryResolveTimeZone(timeZone, utcOffsetMinutes, out var tz, out var tzLabel, out var tzError))
        {
            return WatchtimeOperationResult<WatchtimeReportDto>.BadRequest(tzError!);
        }

        var config = _configProvider.Current;
        var maxRangeDays = config.GetEffectiveMaxRangeDays();
        var nowUtc = _timeProvider.GetUtcNow();
        var nowInTz = TimeZoneInfo.ConvertTime(nowUtc, tz!);
        var todayInTz = DateOnly.FromDateTime(nowInTz.DateTime);

        DateOnly resolvedFrom;
        DateOnly resolvedTo;

        if (fromDate.HasValue || toDate.HasValue)
        {
            resolvedTo = toDate ?? todayInTz;
            resolvedFrom = fromDate ?? resolvedTo.AddDays(-(Math.Clamp(days ?? 30, 1, maxRangeDays) - 1));
            if (resolvedFrom > resolvedTo)
            {
                return WatchtimeOperationResult<WatchtimeReportDto>.BadRequest("fromDate must not be later than toDate.");
            }

            var requestedSpan = resolvedTo.DayNumber - resolvedFrom.DayNumber + 1;
            if (requestedSpan > maxRangeDays)
            {
                return WatchtimeOperationResult<WatchtimeReportDto>.BadRequest(
                    $"Requested date range ({requestedSpan} days) exceeds the configured maximum of {maxRangeDays} days.");
            }
        }
        else
        {
            var clampedDays = Math.Clamp(days ?? 30, 1, maxRangeDays);
            resolvedTo = todayInTz;
            resolvedFrom = resolvedTo.AddDays(-(clampedDays - 1));
        }

        var dayCount = resolvedTo.DayNumber - resolvedFrom.DayNumber + 1;
        var typeFilter = includeItemTypes is { Count: > 0 }
            ? new HashSet<string>(includeItemTypes.Select(k => k.ToString()), StringComparer.OrdinalIgnoreCase)
            : null;

        var targetUser = targetResolution.Value;
        var perDayByType = new Dictionary<DateOnly, Dictionary<string, long>>();
        var totalSessions = 0;

        var isUtc = tz!.Equals(TimeZoneInfo.Utc);
        if (isUtc)
        {
            var buckets = await _store
                .GetDailyBucketsAsync(targetUser.Id, resolvedFrom, resolvedTo, cancellationToken)
                .ConfigureAwait(false);

            foreach (var bucket in buckets)
            {
                if (!DateOnly.TryParseExact(bucket.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                {
                    continue;
                }

                if (typeFilter is not null && !typeFilter.Contains(bucket.ItemType))
                {
                    continue;
                }

                AddDaySeconds(perDayByType, day, bucket.ItemType, bucket.EffectiveSeconds);
                totalSessions += bucket.EffectiveSessionCount;
            }

            foreach (var liveDelta in _liveWatchtimeProvider.GetUnflushedDeltas(targetUser.Id))
            {
                if (liveDelta.UtcDate < resolvedFrom || liveDelta.UtcDate > resolvedTo)
                {
                    continue;
                }

                if (typeFilter is not null && !typeFilter.Contains(liveDelta.ItemType))
                {
                    continue;
                }

                AddDaySeconds(perDayByType, liveDelta.UtcDate, liveDelta.ItemType, liveDelta.AddedSeconds);
                totalSessions += liveDelta.AddedSessionCount;
            }
        }
        else
        {
            var windowStartUtc = new DateTimeOffset(resolvedFrom.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
            var windowEndUtc = new DateTimeOffset(resolvedTo.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero).AddDays(1);

            var sessions = await _store
                .GetSessionsAsync(targetUser.Id, windowStartUtc, windowEndUtc, cancellationToken)
                .ConfigureAwait(false);

            var daysWithSessions = new HashSet<DateOnly>();
            foreach (var session in sessions)
            {
                if (session.ActiveSeconds <= 0)
                {
                    continue;
                }

                if (typeFilter is not null && !typeFilter.Contains(session.ItemType))
                {
                    continue;
                }

                var contributed = DistributeSessionIntoLocalDays(
                    session,
                    tz,
                    resolvedFrom,
                    resolvedTo,
                    perDayByType,
                    daysWithSessions);

                if (contributed)
                {
                    totalSessions++;
                }
            }

            // Include daily-only history (backfilled or pruned older sessions) for days without detailed sessions.
            var dailyBuckets = await _store
                .GetDailyBucketsAsync(targetUser.Id, resolvedFrom, resolvedTo, cancellationToken)
                .ConfigureAwait(false);

            foreach (var bucket in dailyBuckets)
            {
                if (!DateOnly.TryParseExact(bucket.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                {
                    continue;
                }

                if (typeFilter is not null && !typeFilter.Contains(bucket.ItemType))
                {
                    continue;
                }

                if (daysWithSessions.Contains(day))
                {
                    if (bucket.BackfillSeconds > 0)
                    {
                        AddDaySeconds(perDayByType, day, bucket.ItemType, bucket.BackfillSeconds);
                        totalSessions += bucket.BackfillSessionCount;
                    }

                    continue;
                }

                AddDaySeconds(perDayByType, day, bucket.ItemType, bucket.EffectiveSeconds);
                totalSessions += bucket.EffectiveSessionCount;
            }

            // Also include live unflushed seconds mapped to the current local day.
            foreach (var liveDelta in _liveWatchtimeProvider.GetUnflushedDeltas(targetUser.Id))
            {
                if (typeFilter is not null && !typeFilter.Contains(liveDelta.ItemType))
                {
                    continue;
                }

                var localDay = todayInTz;
                if (localDay < resolvedFrom || localDay > resolvedTo)
                {
                    continue;
                }

                AddDaySeconds(perDayByType, localDay, liveDelta.ItemType, liveDelta.AddedSeconds);
                totalSessions += liveDelta.AddedSessionCount;
            }
        }

        var dailyList = new List<WatchtimeDailyEntryDto>(dayCount);
        var byItemType = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        long totalSeconds = 0;
        long totalMovies = 0;
        long totalSeries = 0;
        long totalAudio = 0;
        long totalOther = 0;
        var activeDays = 0;

        for (var i = 0; i < dayCount; i++)
        {
            var day = resolvedFrom.AddDays(i);
            long dayMovies = 0;
            long daySeries = 0;
            long dayAudio = 0;
            long dayOther = 0;

            if (perDayByType.TryGetValue(day, out var typeMap))
            {
                foreach (var (itemType, seconds) in typeMap)
                {
                    if (seconds <= 0)
                    {
                        continue;
                    }

                    byItemType.TryGetValue(itemType, out var existingTypeTotal);
                    byItemType[itemType] = existingTypeTotal + seconds;

                    switch (ClassifyCategory(itemType))
                    {
                        case WatchtimeCategory.Movie:
                            dayMovies += seconds;
                            break;
                        case WatchtimeCategory.Series:
                            daySeries += seconds;
                            break;
                        case WatchtimeCategory.Audio:
                            dayAudio += seconds;
                            break;
                        default:
                            dayOther += seconds;
                            break;
                    }
                }
            }

            var dayTotal = dayMovies + daySeries + dayAudio + dayOther;
            if (dayTotal > 0)
            {
                activeDays++;
            }

            totalSeconds += dayTotal;
            totalMovies += dayMovies;
            totalSeries += daySeries;
            totalAudio += dayAudio;
            totalOther += dayOther;

            dailyList.Add(new WatchtimeDailyEntryDto
            {
                Date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                TotalSeconds = dayTotal,
                MovieSeconds = dayMovies,
                SeriesSeconds = daySeries,
                AudioSeconds = dayAudio,
                OtherSeconds = dayOther
            });
        }

        var nativeUserDto = _userManager.GetUserDto(targetUser, null);
        var orderedByType = byItemType
            .OrderByDescending(kvp => kvp.Value)
            .ThenBy(kvp => kvp.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(kvp => kvp.Key, kvp => kvp.Value, StringComparer.OrdinalIgnoreCase);

        var report = new WatchtimeReportDto
        {
            UserId = targetUser.Id,
            UserName = targetUser.Username,
            PrimaryImageTag = nativeUserDto?.PrimaryImageTag,
            FromDate = resolvedFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ToDate = resolvedTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Days = dayCount,
            TimeZone = tzLabel!,
            TotalSeconds = totalSeconds,
            AverageSecondsPerDay = dayCount > 0 ? totalSeconds / dayCount : 0,
            ActiveDays = activeDays,
            SessionCount = totalSessions,
            Breakdown = new WatchtimeBreakdownDto
            {
                MovieSeconds = totalMovies,
                SeriesSeconds = totalSeries,
                AudioSeconds = totalAudio,
                OtherSeconds = totalOther
            },
            ByItemType = orderedByType,
            AvailableItemTypes = orderedByType.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList(),
            Daily = dailyList
        };

        return WatchtimeOperationResult<WatchtimeReportDto>.Ok(report);
    }

    /// <inheritdoc />
    public async Task<WatchtimeOperationResult<IReadOnlyList<WatchtimeTopItemDto>>> GetTopItemsAsync(
        User currentUser,
        Guid? targetUserId,
        int days,
        int limit,
        IReadOnlyList<BaseItemKind>? includeItemTypes,
        bool rollupSeries,
        bool rollupAlbums,
        CancellationToken cancellationToken)
    {
        var targetResolution = ResolveTargetUser(currentUser, targetUserId);
        if (targetResolution.Status != WatchtimeOperationStatus.Ok || targetResolution.Value is null)
        {
            return MapError<IReadOnlyList<WatchtimeTopItemDto>, User>(targetResolution);
        }

        var config = _configProvider.Current;
        var clampedDays = Math.Clamp(days, 1, config.GetEffectiveMaxRangeDays());
        var clampedLimit = Math.Clamp(limit, 1, 100);

        var nowUtc = _timeProvider.GetUtcNow();
        var fromUtc = nowUtc.AddDays(-clampedDays);
        var sessions = await _store
            .GetSessionsAsync(targetResolution.Value.Id, fromUtc, nowUtc, cancellationToken)
            .ConfigureAwait(false);

        if (sessions.Count == 0)
        {
            return WatchtimeOperationResult<IReadOnlyList<WatchtimeTopItemDto>>.Ok([]);
        }

        var aggregated = new Dictionary<Guid, TopItemAccumulator>();
        foreach (var session in sessions)
        {
            if (session.ActiveSeconds <= 0)
            {
                continue;
            }

            var targetId = session.ItemId;
            if (rollupSeries
                && string.Equals(session.ItemType, nameof(BaseItemKind.Episode), StringComparison.OrdinalIgnoreCase)
                && session.SeriesId.HasValue
                && session.SeriesId.Value != Guid.Empty)
            {
                targetId = session.SeriesId.Value;
            }
            else if (rollupAlbums
                && string.Equals(session.ItemType, nameof(BaseItemKind.Audio), StringComparison.OrdinalIgnoreCase)
                && session.AlbumId.HasValue
                && session.AlbumId.Value != Guid.Empty)
            {
                targetId = session.AlbumId.Value;
            }

            if (!aggregated.TryGetValue(targetId, out var acc))
            {
                acc = new TopItemAccumulator(targetId);
                aggregated[targetId] = acc;
            }

            acc.TotalSeconds += session.ActiveSeconds;
            acc.SessionCount++;
            if (session.EndedAtUtc > acc.LastWatchedAtUtc)
            {
                acc.LastWatchedAtUtc = session.EndedAtUtc;
            }
        }

        if (aggregated.Count == 0)
        {
            return WatchtimeOperationResult<IReadOnlyList<WatchtimeTopItemDto>>.Ok([]);
        }

        // Strict native visibility and optional type filtering for the requesting user.
        var query = new InternalItemsQuery(currentUser)
        {
            ItemIds = aggregated.Keys.ToArray(),
            Recursive = true
        };

        if (includeItemTypes is { Count: > 0 })
        {
            query.IncludeItemTypes = includeItemTypes.ToArray();
        }

        var visibleItems = _libraryManager.GetItemList(query) ?? [];
        if (visibleItems.Count == 0)
        {
            return WatchtimeOperationResult<IReadOnlyList<WatchtimeTopItemDto>>.Ok([]);
        }

        var results = new List<WatchtimeTopItemDto>(visibleItems.Count);
        foreach (var item in visibleItems)
        {
            if (!aggregated.TryGetValue(item.Id, out var acc))
            {
                continue;
            }

            Guid? seriesId = null;
            string? seriesName = null;
            if (item is Episode ep)
            {
                seriesId = ep.SeriesId != Guid.Empty ? ep.SeriesId : null;
                seriesName = ep.SeriesName;
            }

            results.Add(new WatchtimeTopItemDto
            {
                ItemId = item.Id,
                Name = item.Name ?? string.Empty,
                ItemType = item.GetBaseItemKind().ToString(),
                ProductionYear = item.ProductionYear,
                SeriesId = seriesId,
                SeriesName = seriesName,
                TotalSeconds = acc.TotalSeconds,
                TotalHours = Math.Round(acc.TotalSeconds / 3600.0, 2),
                SessionCount = acc.SessionCount,
                LastWatchedAtUtc = acc.LastWatchedAtUtc
            });
        }

        var sorted = results
            .OrderByDescending(r => r.TotalSeconds)
            .ThenByDescending(r => r.SessionCount)
            .ThenByDescending(r => r.LastWatchedAtUtc)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .Take(clampedLimit)
            .ToList();

        return WatchtimeOperationResult<IReadOnlyList<WatchtimeTopItemDto>>.Ok(sorted);
    }

    /// <inheritdoc />
    public async Task<WatchtimeOperationResult<WatchtimeHistoryResponseDto>> GetHistoryAsync(
        User currentUser,
        Guid? targetUserId,
        int startIndex,
        int limit,
        int? days,
        IReadOnlyList<BaseItemKind>? includeItemTypes,
        CancellationToken cancellationToken)
    {
        var targetResolution = ResolveTargetUser(currentUser, targetUserId);
        if (targetResolution.Status != WatchtimeOperationStatus.Ok || targetResolution.Value is null)
        {
            return MapError<WatchtimeHistoryResponseDto, User>(targetResolution);
        }

        var config = _configProvider.Current;
        var clampedStart = Math.Max(0, startIndex);
        var clampedLimit = Math.Clamp(limit, 1, 100);
        DateTimeOffset? fromUtc = null;
        if (days.HasValue)
        {
            var clampedDays = Math.Clamp(days.Value, 1, config.GetEffectiveMaxRangeDays());
            fromUtc = _timeProvider.GetUtcNow().AddDays(-clampedDays);
        }

        var sessions = await _store
            .GetSessionsAsync(targetResolution.Value.Id, fromUtc, null, cancellationToken)
            .ConfigureAwait(false);

        if (sessions.Count == 0)
        {
            return WatchtimeOperationResult<WatchtimeHistoryResponseDto>.Ok(new WatchtimeHistoryResponseDto());
        }

        var distinctItemIds = sessions.Select(s => s.ItemId).Distinct().ToArray();
        var itemQuery = new InternalItemsQuery(currentUser)
        {
            ItemIds = distinctItemIds,
            Recursive = true
        };

        if (includeItemTypes is { Count: > 0 })
        {
            itemQuery.IncludeItemTypes = includeItemTypes.ToArray();
        }

        var visibleById = (_libraryManager.GetItemList(itemQuery) ?? [])
            .ToDictionary(i => i.Id, i => i);

        var visibleEntries = new List<WatchtimeHistoryEntryDto>();
        foreach (var session in sessions)
        {
            if (!visibleById.TryGetValue(session.ItemId, out var item))
            {
                continue;
            }

            Guid? seriesId = session.SeriesId;
            string? seriesName = session.SeriesName;
            Guid? albumId = session.AlbumId;
            string? albumName = session.AlbumName;

            if (item is Episode ep)
            {
                seriesId = ep.SeriesId != Guid.Empty ? ep.SeriesId : seriesId;
                seriesName = !string.IsNullOrWhiteSpace(ep.SeriesName) ? ep.SeriesName : seriesName;
            }
            else if (item is Audio audio)
            {
                albumId = audio.ParentId != Guid.Empty ? audio.ParentId : albumId;
                albumName = !string.IsNullOrWhiteSpace(audio.Album) ? audio.Album : albumName;
            }

            visibleEntries.Add(new WatchtimeHistoryEntryDto
            {
                Id = session.Id,
                ItemId = item.Id,
                ItemName = !string.IsNullOrWhiteSpace(item.Name) ? item.Name : session.ItemName,
                ItemType = item.GetBaseItemKind().ToString(),
                ProductionYear = item.ProductionYear,
                SeriesId = seriesId,
                SeriesName = seriesName,
                AlbumId = albumId,
                AlbumName = albumName,
                StartedAtUtc = session.StartedAtUtc,
                EndedAtUtc = session.EndedAtUtc,
                ActiveSeconds = session.ActiveSeconds,
                ClientName = session.ClientName,
                DeviceName = session.DeviceName,
                PlayMethod = session.PlayMethod,
                Completed = session.Completed,
                Source = session.Source
            });
        }

        var paged = visibleEntries
            .Skip(clampedStart)
            .Take(clampedLimit)
            .ToList();

        return WatchtimeOperationResult<WatchtimeHistoryResponseDto>.Ok(new WatchtimeHistoryResponseDto
        {
            Items = paged,
            TotalRecordCount = visibleEntries.Count
        });
    }

    /// <inheritdoc />
    public async Task<UserWatchtimePreferencesDto> GetUserPreferencesAsync(
        User currentUser,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        var stored = await _preferencesStore.GetAsync(currentUser.Id, cancellationToken).ConfigureAwait(false);
        return BuildPreferencesDto(stored, config);
    }

    /// <inheritdoc />
    public async Task<WatchtimeOperationResult<UserWatchtimePreferencesDto>> UpdateUserPreferencesAsync(
        User currentUser,
        UpdateUserWatchtimePreferencesRequestDto request,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        if (!config.AllowUserPrivacyOverrides)
        {
            return WatchtimeOperationResult<UserWatchtimePreferencesDto>.Forbidden(
                "User privacy overrides are disabled by the server administrator.");
        }

        var record = new WatchtimeUserPreferencesRecord
        {
            TrackingEnabled = request.TrackingEnabled
        };

        await _preferencesStore.SetAsync(currentUser.Id, record, cancellationToken).ConfigureAwait(false);
        return WatchtimeOperationResult<UserWatchtimePreferencesDto>.Ok(
            BuildPreferencesDto(record.IsEmpty ? null : record, config));
    }

    /// <inheritdoc />
    public async Task<WatchtimeOperationResult<WatchtimeClearResultDto>> ClearHistoryAsync(
        User currentUser,
        Guid? targetUserId,
        bool onlyBackfill,
        CancellationToken cancellationToken)
    {
        var targetResolution = ResolveTargetUser(currentUser, targetUserId);
        if (targetResolution.Status != WatchtimeOperationStatus.Ok || targetResolution.Value is null)
        {
            return MapError<WatchtimeClearResultDto, User>(targetResolution);
        }

        var (removedDaily, removedSessions) = await _store
            .ClearUserHistoryAsync(targetResolution.Value.Id, onlyBackfill, cancellationToken)
            .ConfigureAwait(false);

        return WatchtimeOperationResult<WatchtimeClearResultDto>.Ok(new WatchtimeClearResultDto
        {
            RemovedDailyEntries = removedDaily,
            RemovedSessions = removedSessions
        });
    }

    private WatchtimeOperationResult<User> ResolveTargetUser(User currentUser, Guid? targetUserId)
    {
        if (!targetUserId.HasValue || targetUserId.Value == Guid.Empty || targetUserId.Value == currentUser.Id)
        {
            return WatchtimeOperationResult<User>.Ok(currentUser);
        }

        if (!currentUser.HasPermission(PermissionKind.IsAdministrator))
        {
            return WatchtimeOperationResult<User>.Forbidden(
                "Only Jellyfin administrators may query or modify watch time for another user.");
        }

        var target = _userManager.GetUserById(targetUserId.Value);
        if (target is null)
        {
            return WatchtimeOperationResult<User>.NotFound("Target user not found.");
        }

        return WatchtimeOperationResult<User>.Ok(target);
    }

    private static WatchtimeOperationResult<TTarget> MapError<TTarget, TSource>(WatchtimeOperationResult<TSource> source)
    {
        return source.Status switch
        {
            WatchtimeOperationStatus.NotFound => WatchtimeOperationResult<TTarget>.NotFound(source.ErrorMessage ?? "Not found."),
            WatchtimeOperationStatus.Forbidden => WatchtimeOperationResult<TTarget>.Forbidden(source.ErrorMessage ?? "Forbidden."),
            _ => WatchtimeOperationResult<TTarget>.BadRequest(source.ErrorMessage ?? "Bad request.")
        };
    }

    private static bool TryResolveTimeZone(
        string? timeZone,
        int? utcOffsetMinutes,
        out TimeZoneInfo? resolved,
        out string? label,
        out string? errorMessage)
    {
        resolved = null;
        label = null;
        errorMessage = null;

        if (utcOffsetMinutes.HasValue)
        {
            if (utcOffsetMinutes.Value < -720 || utcOffsetMinutes.Value > 840)
            {
                errorMessage = "utcOffsetMinutes must be between -720 and 840.";
                return false;
            }

            if (utcOffsetMinutes.Value == 0)
            {
                resolved = TimeZoneInfo.Utc;
                label = "UTC";
                return true;
            }

            var offset = TimeSpan.FromMinutes(utcOffsetMinutes.Value);
            var sign = offset >= TimeSpan.Zero ? "+" : "-";
            var abs = offset.Duration();
            label = $"UTC{sign}{abs.Hours:D2}:{abs.Minutes:D2}";
            resolved = TimeZoneInfo.CreateCustomTimeZone(label, offset, label, label);
            return true;
        }

        if (string.IsNullOrWhiteSpace(timeZone) || string.Equals(timeZone.Trim(), "UTC", StringComparison.OrdinalIgnoreCase))
        {
            resolved = TimeZoneInfo.Utc;
            label = "UTC";
            return true;
        }

        var trimmed = timeZone.Trim();
        try
        {
            resolved = TimeZoneInfo.FindSystemTimeZoneById(trimmed);
            label = resolved.Id;
            return true;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            errorMessage = $"Unknown time zone '{trimmed}'.";
            return false;
        }
    }

    private static bool DistributeSessionIntoLocalDays(
        WatchtimeSessionRecord session,
        TimeZoneInfo tz,
        DateOnly fromDay,
        DateOnly toDay,
        Dictionary<DateOnly, Dictionary<string, long>> perDayByType,
        HashSet<DateOnly> daysWithSessions)
    {
        var startLocal = TimeZoneInfo.ConvertTime(session.StartedAtUtc, tz);
        var endLocal = TimeZoneInfo.ConvertTime(session.EndedAtUtc >= session.StartedAtUtc ? session.EndedAtUtc : session.StartedAtUtc, tz);
        var startDate = DateOnly.FromDateTime(startLocal.DateTime);
        var endDate = DateOnly.FromDateTime(endLocal.DateTime);

        if (startDate == endDate)
        {
            if (startDate < fromDay || startDate > toDay)
            {
                return false;
            }

            AddDaySeconds(perDayByType, startDate, session.ItemType, session.ActiveSeconds);
            daysWithSessions.Add(startDate);
            return true;
        }

        var wallTotal = (endLocal - startLocal).TotalSeconds;
        if (wallTotal <= 0)
        {
            if (startDate < fromDay || startDate > toDay)
            {
                return false;
            }

            AddDaySeconds(perDayByType, startDate, session.ItemType, session.ActiveSeconds);
            daysWithSessions.Add(startDate);
            return true;
        }

        var contributed = false;
        var remainingActive = session.ActiveSeconds;
        var cursorDate = startDate;
        var cursorInstant = startLocal;

        while (cursorDate <= endDate && remainingActive > 0)
        {
            var nextDayStart = new DateTimeOffset(cursorDate.AddDays(1).ToDateTime(TimeOnly.MinValue), tz.GetUtcOffset(cursorDate.AddDays(1).ToDateTime(TimeOnly.MinValue)));
            var segEnd = cursorDate == endDate || endLocal < nextDayStart ? endLocal : nextDayStart;
            var segWall = Math.Max(0, (segEnd - cursorInstant).TotalSeconds);

            var share = cursorDate == endDate
                ? remainingActive
                : Math.Min(remainingActive, (int)Math.Round(session.ActiveSeconds * (segWall / wallTotal)));

            remainingActive -= share;

            if (share > 0 && cursorDate >= fromDay && cursorDate <= toDay)
            {
                AddDaySeconds(perDayByType, cursorDate, session.ItemType, share);
                daysWithSessions.Add(cursorDate);
                contributed = true;
            }

            cursorDate = cursorDate.AddDays(1);
            cursorInstant = segEnd;
        }

        return contributed;
    }

    private static void AddDaySeconds(
        Dictionary<DateOnly, Dictionary<string, long>> perDayByType,
        DateOnly day,
        string itemType,
        long seconds)
    {
        if (seconds <= 0)
        {
            return;
        }

        if (!perDayByType.TryGetValue(day, out var map))
        {
            map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            perDayByType[day] = map;
        }

        map.TryGetValue(itemType, out var existing);
        map[itemType] = existing + seconds;
    }

    private static WatchtimeCategory ClassifyCategory(string itemType)
    {
        if (string.Equals(itemType, nameof(BaseItemKind.Movie), StringComparison.OrdinalIgnoreCase))
        {
            return WatchtimeCategory.Movie;
        }

        if (string.Equals(itemType, nameof(BaseItemKind.Episode), StringComparison.OrdinalIgnoreCase))
        {
            return WatchtimeCategory.Series;
        }

        if (string.Equals(itemType, nameof(BaseItemKind.Audio), StringComparison.OrdinalIgnoreCase)
            || string.Equals(itemType, nameof(BaseItemKind.AudioBook), StringComparison.OrdinalIgnoreCase))
        {
            return WatchtimeCategory.Audio;
        }

        return WatchtimeCategory.Other;
    }

    private static UserWatchtimePreferencesDto BuildPreferencesDto(
        WatchtimeUserPreferencesRecord? stored,
        PluginConfiguration config)
    {
        var applyOverride = config.AllowUserPrivacyOverrides && stored is not null && !stored.IsEmpty;
        var effective = config.EnableTracking && (!applyOverride || stored!.TrackingEnabled != false);
        return new UserWatchtimePreferencesDto
        {
            TrackingEnabled = effective,
            CanOverride = config.AllowUserPrivacyOverrides && config.EnableTracking,
            UsingServerDefaults = !applyOverride
        };
    }

    private enum WatchtimeCategory
    {
        Movie,
        Series,
        Audio,
        Other
    }

    private sealed class TopItemAccumulator(Guid itemId)
    {
        public Guid ItemId { get; } = itemId;

        public long TotalSeconds { get; set; }

        public int SessionCount { get; set; }

        public DateTimeOffset LastWatchedAtUtc { get; set; }
    }
}
