using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiSocial.Models;
using Jellyfin.Plugin.SchildiSocial.Storage;

namespace Jellyfin.Plugin.SchildiSocial.Services;

/// <summary>Exposes plugin info and manages per-user sharing preferences.</summary>
public interface ISocialPreferencesService
{
    /// <summary>Gets capabilities and defaults.</summary>
    SocialPluginInfoDto GetPluginInfo();

    /// <summary>Gets effective sharing preferences for the caller.</summary>
    Task<SocialPreferencesDto> GetPreferencesAsync(User user, CancellationToken ct);

    /// <summary>Updates caller's sharing overrides.</summary>
    Task<SocialOperationResult<SocialPreferencesDto>> UpdatePreferencesAsync(User user, UpdateSocialPreferencesRequest request, CancellationToken ct);
}

/// <summary>Implementation of <see cref="ISocialPreferencesService"/>.</summary>
public sealed class SocialPreferencesService : ISocialPreferencesService
{
    private readonly ISocialPreferencesStore _store;
    private readonly ISocialConfigurationProvider _config;

    /// <summary>Initializes a new instance of <see cref="SocialPreferencesService"/>.</summary>
    public SocialPreferencesService(ISocialPreferencesStore store, ISocialConfigurationProvider config)
    {
        _store = store;
        _config = config;
    }

    /// <inheritdoc />
    public SocialPluginInfoDto GetPluginInfo()
    {
        var cfg = _config.Current;
        return new SocialPluginInfoDto
        {
            PluginName = "SchildiSocial",
            Version = _config.PluginVersion,
            ShareFavoritesByDefault = cfg.ShareFavoritesByDefault,
            ShareLikesByDefault = cfg.ShareLikesByDefault,
            ShareDislikesByDefault = cfg.ShareDislikesByDefault,
            CommentsEnabled = cfg.EnableComments,
            MomentsEnabled = cfg.EnableMoments,
            BookQuotesEnabled = cfg.EnableBookQuotes,
            AllowUserPrivacyOverrides = cfg.AllowUserPrivacyOverrides,
            MaxCommentLength = cfg.GetEffectiveMaxCommentLength(),
            MaxBatchSize = cfg.GetEffectiveMaxBatchSize()
        };
    }

    /// <inheritdoc />
    public async Task<SocialPreferencesDto> GetPreferencesAsync(User user, CancellationToken ct)
    {
        var cfg = _config.Current;
        var all = await _store.GetAllAsync(ct).ConfigureAwait(false);
        all.TryGetValue(user.Id, out var saved);
        var flags = SocialHelper.ResolveShareFlags(user.Id, all, cfg);

        return new SocialPreferencesDto
        {
            ShareFavorites = flags.Favorites,
            ShareLikes = flags.Likes,
            ShareDislikes = flags.Dislikes,
            CanOverride = cfg.AllowUserPrivacyOverrides,
            UsingServerDefaults = saved is null || (saved.ShareFavorites is null && saved.ShareLikes is null && saved.ShareDislikes is null)
        };
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<SocialPreferencesDto>> UpdatePreferencesAsync(
        User user, UpdateSocialPreferencesRequest request, CancellationToken ct)
    {
        if (!_config.Current.AllowUserPrivacyOverrides)
        {
            return SocialOperationResult<SocialPreferencesDto>.Forbidden("User privacy overrides are disabled.");
        }

        await _store.SaveAsync(new UserSocialPreferencesRecord
        {
            UserId = user.Id,
            ShareFavorites = request.ShareFavorites,
            ShareLikes = request.ShareLikes,
            ShareDislikes = request.ShareDislikes
        }, ct).ConfigureAwait(false);

        return SocialOperationResult<SocialPreferencesDto>.Ok(await GetPreferencesAsync(user, ct).ConfigureAwait(false));
    }
}
