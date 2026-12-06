using Jellyfin.Plugin.SchildiRating.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.SchildiRating.Tests;

public sealed class JsonStoreTests : IDisposable
{
    private readonly string _tempDir;
    private readonly TestDataPathProvider _pathProvider;

    public JsonStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"SchildiRatingTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _pathProvider = new TestDataPathProvider(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task CommentStore_Persists_Updates_Sorts_And_Deletes_Across_Instances()
    {
        var itemId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var t1 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var t2 = t1.AddMinutes(5);

        Guid firstId;
        using (var store = new JsonCommentStore(_pathProvider, NullLogger<JsonCommentStore>.Instance))
        {
            var first = await store.AddAsync(new CommentRecord
            {
                Id = Guid.NewGuid(),
                ItemId = itemId,
                UserId = userId,
                Text = "First!",
                IsSpoiler = false,
                CreatedAtUtc = t1
            }, CancellationToken.None);

            firstId = first.Id;

            await store.AddAsync(new CommentRecord
            {
                Id = Guid.NewGuid(),
                ItemId = itemId,
                UserId = userId,
                Text = "Second!",
                IsSpoiler = true,
                CreatedAtUtc = t2
            }, CancellationToken.None);
        }

        // Reload from disk in a brand-new instance
        using (var reloaded = new JsonCommentStore(_pathProvider, NullLogger<JsonCommentStore>.Instance))
        {
            var newestFirst = await reloaded.GetByItemIdAsync(itemId, newestFirst: true, CancellationToken.None);
            Assert.Equal(2, newestFirst.Count);
            Assert.Equal("Second!", newestFirst[0].Text);
            Assert.Equal("First!", newestFirst[1].Text);

            var oldestFirst = await reloaded.GetByItemIdAsync(itemId, newestFirst: false, CancellationToken.None);
            Assert.Equal("First!", oldestFirst[0].Text);

            var updatedAt = t2.AddMinutes(10);
            var updated = await reloaded.UpdateAsync(firstId, "Edited first", true, updatedAt, CancellationToken.None);
            Assert.NotNull(updated);
            Assert.Equal("Edited first", updated!.Text);
            Assert.True(updated.IsSpoiler);
            Assert.Equal(updatedAt, updated.UpdatedAtUtc);

            var deleted = await reloaded.DeleteAsync(firstId, CancellationToken.None);
            Assert.True(deleted);
            Assert.False(await reloaded.DeleteAsync(firstId, CancellationToken.None));

            var remaining = await reloaded.GetByItemIdAsync(itemId, newestFirst: true, CancellationToken.None);
            Assert.Single(remaining);
            Assert.Equal("Second!", remaining[0].Text);
        }
    }

    [Fact]
    public async Task CommentStore_RecoversGracefully_FromMalformedJson()
    {
        await File.WriteAllTextAsync(Path.Combine(_tempDir, "comments.json"), "{ not valid json");

        using var store = new JsonCommentStore(_pathProvider, NullLogger<JsonCommentStore>.Instance);
        var recent = await store.GetRecentAsync(10, CancellationToken.None);

        Assert.Empty(recent);
    }

    [Fact]
    public async Task CommentStore_HandlesConcurrentWritesSafely()
    {
        var itemId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        using var store = new JsonCommentStore(_pathProvider, NullLogger<JsonCommentStore>.Instance);
        var tasks = Enumerable.Range(0, 20).Select(i =>
            store.AddAsync(new CommentRecord
            {
                Id = Guid.NewGuid(),
                ItemId = itemId,
                UserId = userId,
                Text = $"Comment #{i}",
                CreatedAtUtc = DateTimeOffset.UtcNow.AddSeconds(i)
            }, CancellationToken.None));

        await Task.WhenAll(tasks);

        var all = await store.GetByItemIdAsync(itemId, newestFirst: true, CancellationToken.None);
        Assert.Equal(20, all.Count);
    }

    [Fact]
    public async Task PreferencesStore_SavesReloadsAndClearsDefaults()
    {
        var userId = Guid.NewGuid();

        using (var store = new JsonUserPreferencesStore(_pathProvider, NullLogger<JsonUserPreferencesStore>.Instance))
        {
            Assert.Null(await store.GetAsync(userId, CancellationToken.None));

            await store.SetAsync(userId, new UserPreferencesRecord
            {
                ShareFavorites = false,
                ShareLikes = true,
                ShareDislikes = null
            }, CancellationToken.None);
        }

        using (var reloaded = new JsonUserPreferencesStore(_pathProvider, NullLogger<JsonUserPreferencesStore>.Instance))
        {
            var loaded = await reloaded.GetAsync(userId, CancellationToken.None);
            Assert.NotNull(loaded);
            Assert.False(loaded!.ShareFavorites);
            Assert.True(loaded.ShareLikes);
            Assert.Null(loaded.ShareDislikes);

            // Clearing all fields removes the override record
            await reloaded.SetAsync(userId, new UserPreferencesRecord(), CancellationToken.None);
            Assert.Null(await reloaded.GetAsync(userId, CancellationToken.None));
        }
    }

    private sealed class TestDataPathProvider(string path) : IPluginDataPathProvider
    {
        public string DataDirectoryPath => path;
    }
}
