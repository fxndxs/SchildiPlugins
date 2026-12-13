using Jellyfin.Plugin.SchildiMessage.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.SchildiMessage.Tests;

public sealed class JsonStoresTests
{
    [Fact]
    public async Task MessageStore_Persists_Reads_MarksRead_Hides_Deletes_AndPrunes()
    {
        using var path = new TempDataPathProvider();
        var senderId = Guid.NewGuid();
        var recipientId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

        var msgOld = new DirectMessageRecord
        {
            Id = Guid.NewGuid(),
            ItemId = Guid.NewGuid(),
            SenderUserId = senderId,
            RecipientUserId = recipientId,
            Text = "Old gem",
            CreatedAtUtc = t0
        };
        var msgNew = new DirectMessageRecord
        {
            Id = Guid.NewGuid(),
            ItemId = Guid.NewGuid(),
            SenderUserId = senderId,
            RecipientUserId = recipientId,
            Text = "New release",
            IsSpoiler = true,
            StartPositionTicks = TimeSpan.FromMinutes(12).Ticks,
            CreatedAtUtc = t0.AddDays(5)
        };

        using (var store = new JsonMessageStore(path, NullLogger<JsonMessageStore>.Instance))
        {
            await store.AddRangeAsync([msgOld, msgNew], CancellationToken.None);
        }

        // Reload from disk in a fresh store instance.
        using (var reloaded = new JsonMessageStore(path, NullLogger<JsonMessageStore>.Instance))
        {
            var inbox = await reloaded.GetInboxAsync(recipientId, CancellationToken.None);
            Assert.Equal(2, inbox.Count);
            Assert.Equal(msgNew.Id, inbox[0].Id);
            Assert.Equal(msgOld.Id, inbox[1].Id);
            Assert.Equal(TimeSpan.FromMinutes(12).Ticks, inbox[0].StartPositionTicks);

            var read = await reloaded.MarkReadAsync(msgNew.Id, recipientId, t0.AddDays(6), CancellationToken.None);
            Assert.NotNull(read?.ReadAtUtc);

            var markedAll = await reloaded.MarkAllReadAsync(recipientId, t0.AddDays(7), CancellationToken.None);
            Assert.Equal(1, markedAll);

            // Hiding for recipient leaves sender's sent list intact.
            Assert.True(await reloaded.HideForRecipientAsync(msgNew.Id, recipientId, CancellationToken.None));
            Assert.Single(await reloaded.GetInboxAsync(recipientId, CancellationToken.None));
            Assert.Equal(2, (await reloaded.GetSentAsync(senderId, CancellationToken.None)).Count);

            // Pruning removes records older than cutoff.
            var pruned = await reloaded.PruneOlderThanAsync(t0.AddDays(2), CancellationToken.None);
            Assert.Equal(1, pruned);
            Assert.Empty(await reloaded.GetInboxAsync(recipientId, CancellationToken.None));
            Assert.Single(await reloaded.GetSentAsync(senderId, CancellationToken.None));

            // Permanent delete removes it completely.
            Assert.True(await reloaded.DeleteAsync(msgNew.Id, CancellationToken.None));
            Assert.Empty(await reloaded.GetSentAsync(senderId, CancellationToken.None));
        }
    }

    [Fact]
    public async Task ShareLinkStore_RejectsDuplicates_FiltersExpired_AndPrunes()
    {
        using var path = new TempDataPathProvider();
        var userId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

        var active = new ShareLinkRecord
        {
            Code = "AbCd123456",
            ItemId = Guid.NewGuid(),
            CreatorUserId = userId,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(7)
        };
        var expired = new ShareLinkRecord
        {
            Code = "ExPiReD999",
            ItemId = Guid.NewGuid(),
            CreatorUserId = userId,
            CreatedAtUtc = now.AddDays(-10),
            ExpiresAtUtc = now.AddDays(-1)
        };

        using (var store = new JsonShareLinkStore(path, NullLogger<JsonShareLinkStore>.Instance))
        {
            Assert.True(await store.TryAddAsync(active, CancellationToken.None));
            Assert.False(await store.TryAddAsync(active, CancellationToken.None));
            Assert.True(await store.TryAddAsync(expired, CancellationToken.None));
        }

        using (var reloaded = new JsonShareLinkStore(path, NullLogger<JsonShareLinkStore>.Instance))
        {
            var myActive = await reloaded.GetActiveByCreatorAsync(userId, now, CancellationToken.None);
            Assert.Single(myActive);
            Assert.Equal(active.Code, myActive[0].Code);

            var pruned = await reloaded.PruneExpiredAsync(now, CancellationToken.None);
            Assert.Equal(1, pruned);
            Assert.Null(await reloaded.GetByCodeAsync(expired.Code, CancellationToken.None));
            Assert.NotNull(await reloaded.GetByCodeAsync(active.Code, CancellationToken.None));
        }
    }

    [Fact]
    public async Task PreferencesStore_PersistsAndClearsEmptyOverrides()
    {
        using var path = new TempDataPathProvider();
        var userId = Guid.NewGuid();

        using (var store = new JsonMessagePreferencesStore(path, NullLogger<JsonMessagePreferencesStore>.Instance))
        {
            await store.SetAsync(userId, new MessageUserPreferencesRecord
            {
                AcceptMessages = false,
                ReceiveLiveNotifications = false
            }, CancellationToken.None);
        }

        using (var reloaded = new JsonMessagePreferencesStore(path, NullLogger<JsonMessagePreferencesStore>.Instance))
        {
            var loaded = await reloaded.GetAsync(userId, CancellationToken.None);
            Assert.NotNull(loaded);
            Assert.False(loaded!.AcceptMessages);
            Assert.False(loaded.ReceiveLiveNotifications);

            await reloaded.SetAsync(userId, new MessageUserPreferencesRecord(), CancellationToken.None);
            Assert.Null(await reloaded.GetAsync(userId, CancellationToken.None));
        }
    }
}
