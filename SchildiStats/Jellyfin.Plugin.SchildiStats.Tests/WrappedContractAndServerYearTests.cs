using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiStats.Configuration;
using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Services;
using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using Moq;
using MusicTrack = MediaBrowser.Controller.Entities.Audio.Audio;
using Xunit;

namespace Jellyfin.Plugin.SchildiStats.Tests;

public sealed class WrappedContractAndServerYearTests
{
    private static User MakeUser(string name) => new(name, "default", "default");

    [Fact]
    public async Task Wrapped_DistinctTitlesCountsSeries_GenresUseSessionTotal_BookwormIncludesAudiobooks()
    {
        using var path = new TempStatsPath();
        using var store = new JsonStatsStore(path);
        var time = new FakeStatsTime(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
        var user = MakeUser("Findus");
        var audioBook = new AudioBook { Id = Guid.NewGuid(), Name = "Dune Audio" };
        var library = new Mock<ILibraryManager>();
        library.Setup(l => l.GetItemById(audioBook.Id)).Returns(audioBook);

        var svc = new WrappedService(new Mock<IUserManager>().Object, library.Object, store, new StaticStatsConfig(new PluginConfiguration()), time);

        async Task Add(Guid itemId, string name, string type, long seconds, DateTimeOffset start, Guid? seriesId = null, string? seriesName = null, List<string>? genres = null)
        {
            await store.AddSessionAsync(new StatsSessionRecord
            {
                Id = Guid.NewGuid(), UserId = user.Id, ItemId = itemId, ItemName = name, ItemType = type,
                SeriesId = seriesId, SeriesName = seriesName, Genres = genres ?? [],
                ActiveSeconds = seconds, StartedAtUtc = start, EndedAtUtc = start.AddSeconds(seconds)
            }, alsoAddDailyDelta: true, CancellationToken.None);
        }

        // 10 Folgen derselben Serie -> zählt als 1 Titel, nicht 10.
        var darkId = Guid.NewGuid();
        for (var i = 0; i < 10; i++)
            await Add(Guid.NewGuid(), $"Ep {i + 1}", "Episode", 1800, new DateTimeOffset(2026, 3, 1 + i, 20, 0, 0, TimeSpan.Zero), darkId, "Dark", ["Sci-Fi", "Mystery", "Drama"]);

        // Ein Film mit 3 Genres -> jedes Genre trägt den Anteil der Gesamtzeit (Summe darf über 100 liegen).
        var duneId = Guid.NewGuid();
        await Add(duneId, "Dune", "Movie", 7200, new DateTimeOffset(2026, 4, 1, 21, 0, 0, TimeSpan.Zero), genres: ["Sci-Fi", "Drama", "Adventure"]);

        // 6 Std. E-Book + 5 Std. Hörbuch = 11 Std. -> Bookworm, und AudiobookSeconds separat ausgewiesen.
        await Add(Guid.NewGuid(), "Der Hobbit", "Book", 6 * 3600, new DateTimeOffset(2026, 5, 1, 10, 0, 0, TimeSpan.Zero));
        await Add(audioBook.Id, "Dune Audio", "Audio", 5 * 3600, new DateTimeOffset(2026, 5, 2, 11, 0, 0, TimeSpan.Zero));

        // Vorjahr (2025): 3600 s Video, 1800 s Buch -> je nach Media-Filter passend gezählt.
        await Add(Guid.NewGuid(), "Old Movie", "Movie", 3600, new DateTimeOffset(2025, 6, 1, 20, 0, 0, TimeSpan.Zero));
        await Add(Guid.NewGuid(), "Old Book", "Book", 1800, new DateTimeOffset(2025, 6, 2, 20, 0, 0, TimeSpan.Zero));

        var all = (await svc.GetWrappedAsync(user, null, 2026, null, null, CancellationToken.None)).Value!;
        Assert.Equal(4, all.DistinctTitles); // Dark (1) + Dune (1) + Hobbit (1) + Dune Audio (1)
        Assert.Equal(5 * 3600, all.AudiobookSeconds);
        Assert.Equal(5 * 3600, all.Breakdown.AudioSeconds); // steckt weiter in Breakdown.AudioSeconds
        Assert.Contains("Bookworm", all.Milestones);
        Assert.Equal(5400, all.PreviousYearSeconds);
        Assert.Equal(24, all.HourlySeconds.Count);
        Assert.Equal(10 * 1800, all.HourlySeconds[20]);
        Assert.Equal(7200, all.HourlySeconds[21]);

        var video = (await svc.GetWrappedAsync(user, null, 2026, null, "video", CancellationToken.None)).Value!;
        Assert.Equal(3600, video.PreviousYearSeconds);
        Assert.Equal(2, video.DistinctTitles);
        // Video gesamt: 18000 (Dark) + 7200 (Dune) = 25200 -> Sci-Fi und Drama je 100 %!
        Assert.Equal(100.0, video.TopGenres.First(g => g.Name == "Sci-Fi").Percentage);
        Assert.Equal(100.0, video.TopGenres.First(g => g.Name == "Drama").Percentage);
        Assert.True(video.TopGenres.Sum(g => g.Percentage) > 100.0);
        // Rekordtag Video: 1. April (Dune 7200 s); stärkster Monat: März (Dark 18000 s).
        Assert.Equal(duneId, Assert.Single(video.BingeDayTitles).ItemId);
        Assert.Equal(darkId, Assert.Single(video.BusiestMonthTitles).ItemId);
        Assert.Equal(darkId, video.FirstTitle?.ItemId);
        Assert.Equal(duneId, video.LastTitle?.ItemId);
        Assert.Equal([darkId, duneId], video.WallItemIds);

        // Monatsbericht: PreviousYearSeconds == null, BusiestMonthTitles leer.
        var march = (await svc.GetWrappedAsync(user, null, 2026, 3, "video", CancellationToken.None)).Value!;
        Assert.Null(march.PreviousYearSeconds);
        Assert.Empty(march.BusiestMonthTitles);
    }

    [Fact]
    public void Metrics_FirstLastSkipsShortPreviews_AndHighlightsAndWallResolveSeriesAndAlbums()
    {
        var darkId = Guid.NewGuid();
        var duneId = Guid.NewGuid();
        var albumId = Guid.NewGuid();
        var album = new MusicAlbum { Id = albumId, Name = "Discovery" };
        var track1 = new MusicTrack { Id = Guid.NewGuid(), Name = "One More Time", Album = "Discovery", ParentId = albumId };
        var track2 = new MusicTrack { Id = Guid.NewGuid(), Name = "Aerodynamic", Album = "Discovery", ParentId = albumId };

        BaseItem? Lookup(Guid id) => id == track1.Id ? track1 : id == track2.Id ? track2 : id == albumId ? album : null;

        var sessions = new List<StatsSessionRecord>
        {
            // Kurz angespielter Film (4 Min.) -> wird übersprungen.
            new() { Id = Guid.NewGuid(), ItemId = Guid.NewGuid(), ItemName = "Preview", ItemType = "Movie", ActiveSeconds = 240, StartedAtUtc = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero), EndedAtUtc = new DateTimeOffset(2026, 1, 1, 10, 4, 0, TimeSpan.Zero) },
            // Erste gültige Sitzung: Folge einer Serie -> meldet Serie + Serienname.
            new() { Id = Guid.NewGuid(), ItemId = Guid.NewGuid(), ItemName = "Geheimnisse", ItemType = "Episode", SeriesId = darkId, SeriesName = "Dark", ActiveSeconds = 3000, StartedAtUtc = new DateTimeOffset(2026, 1, 5, 20, 0, 0, TimeSpan.Zero), EndedAtUtc = new DateTimeOffset(2026, 1, 5, 20, 50, 0, TimeSpan.Zero) },
            // Film am selben Rekordtag.
            new() { Id = Guid.NewGuid(), ItemId = duneId, ItemName = "Dune", ItemType = "Movie", ActiveSeconds = 7200, StartedAtUtc = new DateTimeOffset(2026, 1, 5, 21, 0, 0, TimeSpan.Zero), EndedAtUtc = new DateTimeOffset(2026, 1, 5, 23, 0, 0, TimeSpan.Zero) },
            // Kurz angespielter Song (20 s < 30 s) -> übersprungen.
            new() { Id = Guid.NewGuid(), ItemId = track1.Id, ItemName = "One More Time", ItemType = "Audio", ActiveSeconds = 20, StartedAtUtc = new DateTimeOffset(2026, 12, 31, 23, 0, 0, TimeSpan.Zero), EndedAtUtc = new DateTimeOffset(2026, 12, 31, 23, 0, 20, TimeSpan.Zero) },
            // Gültiger Song (45 s >= 30 s) -> zählt als letzter Titel.
            new() { Id = Guid.NewGuid(), ItemId = track2.Id, ItemName = "Aerodynamic", ItemType = "Audio", ActiveSeconds = 45, StartedAtUtc = new DateTimeOffset(2026, 12, 20, 18, 0, 0, TimeSpan.Zero), EndedAtUtc = new DateTimeOffset(2026, 12, 20, 18, 0, 45, TimeSpan.Zero) },
        };

        var (first, last) = WrappedMetrics.ComputeFirstAndLast(sessions, Lookup);
        Assert.NotNull(first);
        Assert.Equal(darkId, first!.ItemId);
        Assert.Equal("Dark", first.Name);
        Assert.Equal("Series", first.ItemType);
        Assert.Equal("2026-01-05", first.Date);

        Assert.NotNull(last);
        Assert.Equal(track2.Id, last!.ItemId);
        Assert.Equal("Aerodynamic", last.Name);
        Assert.Equal("2026-12-20", last.Date);

        // Video-Höhepunkte: stärkster Film + stärkste Serie, meiste Zeit zuerst (Dune 7200 > Dark 3000).
        var videoHighlights = WrappedMetrics.ComputeHighlights(sessions, "Video", Lookup);
        Assert.Equal([duneId, darkId], videoHighlights.Select(x => x.ItemId));

        // Musik-Höhepunkt: ein Eintrag (Album statt Song).
        var musicHighlights = WrappedMetrics.ComputeHighlights(sessions.Where(s => s.ItemType == "Audio"), "Music", Lookup);
        Assert.Equal([albumId], musicHighlights.Select(x => x.ItemId));
        Assert.Equal("Discovery", musicHighlights[0].Name);

        // WallItemIds: Serie statt Folge, Album statt Song, nach Zeit sortiert.
        var wall = WrappedMetrics.ComputeWallItemIds(sessions, Lookup);
        Assert.Equal([duneId, darkId], wall.Take(2));
        Assert.Contains(albumId, wall);
        Assert.DoesNotContain(track1.Id, wall);
        Assert.DoesNotContain(track2.Id, wall);
    }

    [Fact]
    public void Metrics_WallItemIdsCapsAt40DistinctItems()
    {
        var sessions = Enumerable.Range(1, 50).Select(i => new StatsSessionRecord
        {
            Id = Guid.NewGuid(), ItemId = Guid.NewGuid(), ItemName = $"M{i}", ItemType = "Movie",
            ActiveSeconds = i * 60, StartedAtUtc = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero)
        }).ToList();

        var wall = WrappedMetrics.ComputeWallItemIds(sessions, _ => null);
        Assert.Equal(40, wall.Count);
        Assert.Equal(sessions[^1].ItemId, wall[0]);
    }

    [Fact]
    public async Task Buddy_UsesCosineMeasureForSelectionAndPercent()
    {
        using var path = new TempStatsPath();
        using var store = new JsonStatsStore(path);
        var time = new FakeStatsTime(new DateTimeOffset(2026, 12, 15, 20, 0, 0, TimeSpan.Zero));
        var me = MakeUser("Findus");
        var tiny = MakeUser("Tiny");   // 2 Titel, beide geteilt -> 2 / sqrt(10 * 2) = 44.7 % -> 45 %
        var match = MakeUser("Match"); // 8 Titel, 6 geteilt -> 6 / sqrt(10 * 8) = 67.1 % -> 67 %
        var users = new Mock<IUserManager>();
        foreach (var u in new[] { me, tiny, match }) users.Setup(m => m.GetUserById(u.Id)).Returns(u);
        var svc = new WrappedService(users.Object, new Mock<ILibraryManager>().Object, store,
            new StaticStatsConfig(new PluginConfiguration { EnableLeaderboard = true }), time);

        foreach (var u in new[] { tiny, match })
            await store.SavePreferencesAsync(new UserStatsPreferencesRecord { UserId = u.Id, ShowOnLeaderboard = true }, CancellationToken.None);

        var movies = Enumerable.Range(0, 12).Select(_ => Guid.NewGuid()).ToArray();
        async Task Watch(User u, IEnumerable<Guid> ids)
        {
            foreach (var id in ids)
            {
                await store.AddSessionAsync(new StatsSessionRecord
                {
                    Id = Guid.NewGuid(), UserId = u.Id, ItemId = id, ItemName = id.ToString()[..4], ItemType = "Movie",
                    ActiveSeconds = 3600, StartedAtUtc = time.GetUtcNow().AddDays(-2), EndedAtUtc = time.GetUtcNow().AddDays(-2).AddHours(1)
                }, alsoAddDailyDelta: false, CancellationToken.None);
            }
        }

        await Watch(me, movies[..10]);
        await Watch(tiny, movies[..2]);
        await Watch(match, movies[..6].Concat(movies[10..12]));

        var result = (await svc.GetBuddyAsync(me, 2026, "video", CancellationToken.None)).Value!;
        Assert.Equal(match.Id, result.UserId);
        Assert.Equal(67, result.MatchPercent);
        Assert.Equal(45, WrappedMetrics.ComputeBuddyMatchPercent(2, 10, 2));
    }

    [Fact]
    public async Task ServerYear_CountsOptedInOnly_RequiresTwoParticipants_AndRanksByViewersThenTime()
    {
        using var path = new TempStatsPath();
        using var store = new JsonStatsStore(path);
        var time = new FakeStatsTime(new DateTimeOffset(2026, 12, 20, 20, 0, 0, TimeSpan.Zero));
        var a = MakeUser("A");
        var b = MakeUser("B");
        var c = MakeUser("C");
        var privateUser = MakeUser("Private");

        var library = new Mock<ILibraryManager>();
        library.Setup(l => l.GetItemById<BaseItem>(It.IsAny<Guid>(), It.IsAny<User>())).Returns(new Movie());
        var svc = new ServerYearService(library.Object, store, new StaticStatsConfig(new PluginConfiguration { EnableLeaderboard = true }), time);

        // Nur ein Nutzer zugestimmt -> 404.
        await store.SavePreferencesAsync(new UserStatsPreferencesRecord { UserId = a.Id, ShowOnLeaderboard = true }, CancellationToken.None);
        var m1 = Guid.NewGuid();
        var m2 = Guid.NewGuid();
        var s1 = Guid.NewGuid();
        async Task Add(User u, Guid id, string name, string type, long secs, Guid? seriesId = null)
        {
            await store.AddSessionAsync(new StatsSessionRecord
            {
                Id = Guid.NewGuid(), UserId = u.Id, ItemId = id, ItemName = name, ItemType = type,
                SeriesId = seriesId, SeriesName = seriesId.HasValue ? name : null,
                ActiveSeconds = secs, StartedAtUtc = new DateTimeOffset(2026, 6, 1, 20, 0, 0, TimeSpan.Zero),
                EndedAtUtc = new DateTimeOffset(2026, 6, 1, 20, 0, 0, TimeSpan.Zero).AddSeconds(secs)
            }, alsoAddDailyDelta: false, CancellationToken.None);
        }

        await Add(a, m1, "Dune", "Movie", 3600);
        await Add(privateUser, m1, "Dune", "Movie", 99999); // nicht zugestimmt -> zählt nicht
        Assert.Equal(StatsOperationStatus.NotFound, (await svc.GetServerYearAsync(a, 2026, "video", CancellationToken.None)).Status);

        // Jetzt stimmen B und C zu.
        await store.SavePreferencesAsync(new UserStatsPreferencesRecord { UserId = b.Id, ShowOnLeaderboard = true }, CancellationToken.None);
        await store.SavePreferencesAsync(new UserStatsPreferencesRecord { UserId = c.Id, ShowOnLeaderboard = true }, CancellationToken.None);
        // m1: 3 Zuschauer (weniger Gesamtzeit), m2: 2 Zuschauer (viel Gesamtzeit) -> m1 gewinnt nach Zuschauerzahl!
        await Add(b, m1, "Dune", "Movie", 3600);
        await Add(c, m1, "Dune", "Movie", 3600);
        await Add(a, m2, "Interstellar", "Movie", 50000);
        await Add(b, m2, "Interstellar", "Movie", 50000);
        await Add(a, Guid.NewGuid(), "Dark", "Episode", 4000, s1);
        await Add(b, Guid.NewGuid(), "Dark", "Episode", 4000, s1);

        var year = (await svc.GetServerYearAsync(a, 2026, "video", CancellationToken.None)).Value!;
        Assert.Equal(3, year.Participants);
        Assert.Equal(3 * 3600 + 100000 + 8000, year.TotalSeconds);
        Assert.Equal([m1, m2], year.TopMovies.Select(x => x.ItemId));
        Assert.Equal([3, 2], year.TopMovies.Select(x => x.Viewers));
        Assert.Equal(s1, Assert.Single(year.TopSeries).ItemId);
        Assert.Equal(2, year.TopSeries[0].Viewers);
        Assert.Empty(year.TopTitles);

        // Was A nicht sehen darf, taucht bei A nicht auf, bei B weiterhin.
        library.Setup(l => l.GetItemById<BaseItem>(m1, a)).Returns((BaseItem?)null);
        Assert.Equal([m2], (await svc.GetServerYearAsync(a, 2026, "video", CancellationToken.None)).Value!.TopMovies.Select(x => x.ItemId));
        Assert.Equal([m1, m2], (await svc.GetServerYearAsync(b, 2026, "video", CancellationToken.None)).Value!.TopMovies.Select(x => x.ItemId));

        // Bücher: nur 1 Leser -> 404; zweiter Leser -> TopTitles gefüllt.
        var bookId = Guid.NewGuid();
        await Add(a, bookId, "Der Hobbit", "Book", 3600);
        Assert.Equal(StatsOperationStatus.NotFound, (await svc.GetServerYearAsync(a, 2026, "books", CancellationToken.None)).Status);
        await Add(b, bookId, "Der Hobbit", "Book", 1800);
        var books = (await svc.GetServerYearAsync(a, 2026, "books", CancellationToken.None)).Value!;
        Assert.Equal(2, books.Participants);
        Assert.Empty(books.TopMovies);
        Assert.Empty(books.TopSeries);
        Assert.Equal(bookId, Assert.Single(books.TopTitles).ItemId);
        Assert.Equal(2, books.TopTitles[0].Viewers);

        // Musik: gruppiert nach Album.
        var albumId = Guid.NewGuid();
        var album = new MusicAlbum { Id = albumId, Name = "Discovery" };
        var songA = new MusicTrack { Id = Guid.NewGuid(), Name = "Track A", Album = "Discovery", ParentId = albumId };
        var songB = new MusicTrack { Id = Guid.NewGuid(), Name = "Track B", Album = "Discovery", ParentId = albumId };
        library.Setup(l => l.GetItemById(albumId)).Returns(album);
        library.Setup(l => l.GetItemById(songA.Id)).Returns(songA);
        library.Setup(l => l.GetItemById(songB.Id)).Returns(songB);
        await Add(a, songA.Id, "Track A", "Audio", 300);
        await Add(b, songB.Id, "Track B", "Audio", 300);
        var music = (await svc.GetServerYearAsync(a, 2026, "music", CancellationToken.None)).Value!;
        Assert.Equal(2, music.Participants);
        Assert.Equal(albumId, Assert.Single(music.TopTitles).ItemId);
        Assert.Equal("MusicAlbum", music.TopTitles[0].ItemType);
        Assert.Equal(2, music.TopTitles[0].Viewers);

        // Deaktivierte Bestenliste -> 403.
        var disabled = new ServerYearService(library.Object, store, new StaticStatsConfig(new PluginConfiguration { EnableLeaderboard = false }), time);
        Assert.Equal(StatsOperationStatus.Forbidden, (await disabled.GetServerYearAsync(a, 2026, null, CancellationToken.None)).Status);
    }
}
