using System.Text;
using System.Text.Json;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiLibrary.Models;
using Jellyfin.Plugin.SchildiLibrary.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiLibrary.Services;

/// <summary>Manages SchildiBooks CRDT highlight sync, Markdown export, and cross-device profile namespace sync.</summary>
public interface ISyncService
{
    /// <summary>Gets all highlights (including tombstones) for a user's book.</summary>
    Task<LibraryOperationResult<MergeBookHighlightsResponseDto>> GetBookHighlightsAsync(User user, Guid itemId, CancellationToken ct);

    /// <summary>Merges client highlights using conflict-free per-highlight timestamps and tombstones.</summary>
    Task<LibraryOperationResult<MergeBookHighlightsResponseDto>> MergeBookHighlightsAsync(User user, Guid itemId, MergeBookHighlightsRequest request, CancellationToken ct);

    /// <summary>Exports non-deleted highlights and notes of a book as clean Markdown.</summary>
    Task<LibraryOperationResult<string>> ExportBookHighlightsMarkdownAsync(User user, Guid itemId, CancellationToken ct);

    /// <summary>Gets a saved profile sync namespace (e.g. trackMemory, homeLayout, musicPresets).</summary>
    Task<LibraryOperationResult<ProfileNamespaceDto>> GetNamespaceAsync(User user, string ns, CancellationToken ct);

    /// <summary>Saves a profile sync namespace JSON payload.</summary>
    Task<LibraryOperationResult<ProfileNamespaceDto>> SaveNamespaceAsync(User user, string ns, UpdateProfileNamespaceRequest request, CancellationToken ct);
}

/// <summary>Implementation of <see cref="ISyncService"/>.</summary>
public sealed class SyncService : ISyncService
{
    private readonly ILibraryManager _library;
    private readonly ISyncStore _store;
    private readonly ILibraryConfigurationProvider _config;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="SyncService"/>.</summary>
    public SyncService(ILibraryManager library, ISyncStore store, ILibraryConfigurationProvider config)
        : this(library, store, config, TimeProvider.System)
    {
    }

    internal SyncService(ILibraryManager library, ISyncStore store, ILibraryConfigurationProvider config, TimeProvider time)
    {
        _library = library;
        _store = store;
        _config = config;
        _time = time;
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<MergeBookHighlightsResponseDto>> GetBookHighlightsAsync(User user, Guid itemId, CancellationToken ct)
    {
        if (!_config.Current.EnableBookSync) return LibraryOperationResult<MergeBookHighlightsResponseDto>.Forbidden("Book sync is disabled.");
        if (_library.GetItemById<BaseItem>(itemId, user) is null) return LibraryOperationResult<MergeBookHighlightsResponseDto>.NotFound("Book not found.");

        var list = await _store.GetHighlightsAsync(user.Id, itemId, ct).ConfigureAwait(false);
        return LibraryOperationResult<MergeBookHighlightsResponseDto>.Ok(new MergeBookHighlightsResponseDto
        {
            ItemId = itemId,
            Highlights = list
        });
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<MergeBookHighlightsResponseDto>> MergeBookHighlightsAsync(
        User user, Guid itemId, MergeBookHighlightsRequest request, CancellationToken ct)
    {
        if (!_config.Current.EnableBookSync) return LibraryOperationResult<MergeBookHighlightsResponseDto>.Forbidden("Book sync is disabled.");
        if (_library.GetItemById<BaseItem>(itemId, user) is null) return LibraryOperationResult<MergeBookHighlightsResponseDto>.NotFound("Book not found.");

        var merged = await _store.MergeHighlightsAsync(user.Id, itemId, request.Highlights ?? [], ct).ConfigureAwait(false);
        return LibraryOperationResult<MergeBookHighlightsResponseDto>.Ok(new MergeBookHighlightsResponseDto
        {
            ItemId = itemId,
            Highlights = merged
        });
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<string>> ExportBookHighlightsMarkdownAsync(User user, Guid itemId, CancellationToken ct)
    {
        if (!_config.Current.EnableBookSync) return LibraryOperationResult<string>.Forbidden("Book sync is disabled.");
        var book = _library.GetItemById<BaseItem>(itemId, user);
        if (book is null) return LibraryOperationResult<string>.NotFound("Book not found.");

        var highlights = (await _store.GetHighlightsAsync(user.Id, itemId, ct).ConfigureAwait(false))
            .Where(h => !h.Deleted)
            .ToList();

        var sb = new StringBuilder();
        sb.Append("# ").AppendLine(book.Name ?? "Buchnotizen");
        sb.AppendLine();

        if (highlights.Count == 0)
        {
            sb.AppendLine("_Keine Markierungen vorhanden._");
            return LibraryOperationResult<string>.Ok(sb.ToString());
        }

        foreach (var h in highlights)
        {
            if (!string.IsNullOrWhiteSpace(h.ChapterTitle))
            {
                sb.Append("## ").AppendLine(h.ChapterTitle.Trim());
            }

            if (!string.IsNullOrWhiteSpace(h.Quote))
            {
                sb.Append("> ").AppendLine(h.Quote.Trim().Replace("\n", "\n> "));
            }

            if (!string.IsNullOrWhiteSpace(h.Note))
            {
                sb.AppendLine();
                sb.AppendLine(h.Note.Trim());
            }

            sb.AppendLine();
        }

        return LibraryOperationResult<string>.Ok(sb.ToString());
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<ProfileNamespaceDto>> GetNamespaceAsync(User user, string ns, CancellationToken ct)
    {
        if (!_config.Current.EnableProfileSync) return LibraryOperationResult<ProfileNamespaceDto>.Forbidden("Profile sync is disabled.");
        if (!IsValidNamespace(ns)) return LibraryOperationResult<ProfileNamespaceDto>.BadRequest("Invalid namespace name.");

        var rec = await _store.GetNamespaceAsync(user.Id, ns.Trim(), ct).ConfigureAwait(false);
        if (rec is null)
        {
            using var emptyDoc = JsonDocument.Parse("{}");
            return LibraryOperationResult<ProfileNamespaceDto>.Ok(new ProfileNamespaceDto
            {
                Namespace = ns.Trim(),
                Payload = emptyDoc.RootElement.Clone(),
                UpdatedAtUtc = DateTimeOffset.MinValue
            });
        }

        using var doc = JsonDocument.Parse(rec.RawJson);
        return LibraryOperationResult<ProfileNamespaceDto>.Ok(new ProfileNamespaceDto
        {
            Namespace = rec.Namespace,
            Payload = doc.RootElement.Clone(),
            UpdatedAtUtc = rec.UpdatedAtUtc
        });
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<ProfileNamespaceDto>> SaveNamespaceAsync(
        User user, string ns, UpdateProfileNamespaceRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableProfileSync) return LibraryOperationResult<ProfileNamespaceDto>.Forbidden("Profile sync is disabled.");
        if (!IsValidNamespace(ns)) return LibraryOperationResult<ProfileNamespaceDto>.BadRequest("Invalid namespace name.");

        var rawJson = request.Payload.ValueKind == JsonValueKind.Undefined ? "{}" : request.Payload.GetRawText();
        if (Encoding.UTF8.GetByteCount(rawJson) > cfg.GetEffectiveMaxNamespaceBytes())
        {
            return LibraryOperationResult<ProfileNamespaceDto>.BadRequest("Namespace payload exceeds configured size limit.");
        }

        var saved = await _store.SaveNamespaceAsync(user.Id, ns.Trim(), rawJson, _time.GetUtcNow(), ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(saved.RawJson);
        return LibraryOperationResult<ProfileNamespaceDto>.Ok(new ProfileNamespaceDto
        {
            Namespace = saved.Namespace,
            Payload = doc.RootElement.Clone(),
            UpdatedAtUtc = saved.UpdatedAtUtc
        });
    }

    private static bool IsValidNamespace(string? ns) =>
        !string.IsNullOrWhiteSpace(ns)
        && ns.Length <= 64
        && ns.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.');
}
