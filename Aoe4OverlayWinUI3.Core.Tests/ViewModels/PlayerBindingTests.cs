using Aoe4OverlayWinUI3.Contracts.Services;
using Aoe4OverlayWinUI3.Core.Contracts.Services;
using Aoe4OverlayWinUI3.Core.Models;
using Aoe4OverlayWinUI3.Messages;
using Aoe4OverlayWinUI3.Services;
using Aoe4OverlayWinUI3.ViewModels;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Dispatching;
using System.Text.Json;

namespace Aoe4OverlayWinUI3.Core.Tests.ViewModels;

// 同一测试类内串行执行，避免共享的消息总线和战绩缓存影响其他用例。
public sealed class PlayerBindingTests : IDisposable
{
    private readonly SavedProfile _settings = new();
    private readonly TestApi _api = new();

    private void Bind(long? id)
    {
        _settings.Id = id?.ToString();
        var player = id.HasValue ? new Player { ProfileId = id.Value } : null;
        StrongReferenceMessenger.Default.Send(new PlayerChangedMessage(player));
    }

    public void Dispose() => Bind(null);

    [Fact]
    public async Task History_ReturningToCachedPagePreservesRowsUntilRefresh()
    {
        var requests = 0;
        _api.History = (_, _) => Task.FromResult<List<GameMatch>>([new() { Duration = ++requests }]);
        var page = new GamesListViewModel(_api, _settings);
        await page.LoadDataAsync(useCache: true);
        var row = Assert.Single(page.Games);
        var changes = 0;
        page.Games.CollectionChanged += (_, _) => changes++;

        page.OnNavigatedFrom();
        await page.LoadDataAsync(useCache: true);
        Assert.Equal(1, requests);
        Assert.Equal(0, changes);
        Assert.Same(row, Assert.Single(page.Games));

        await page.LoadDataAsync();
        Assert.Equal("0:02", Assert.Single(page.Games).Duration);
    }

    [Fact]
    public async Task History_CachedPageDropsOldRowsBeforeLoadingChangedBinding()
    {
        _api.History = (_, _) => Task.FromResult<List<GameMatch>>([new() { Duration = 1 }]);
        var page = new GamesListViewModel(_api, _settings);
        await page.LoadDataAsync();
        page.OnNavigatedFrom();

        Bind(null);
        Bind(1);
        _api.History = (_, _) => throw new HttpRequestException();
        await page.LoadDataAsync(useCache: true);
        Assert.True(page.HasLoadError);
        Assert.Empty(page.Games);
    }

    [Fact]
    public async Task History_ReusesCacheOnlyForSamePlayer()
    {
        var requests = new List<string>();
        _api.History = (id, _) =>
        {
            requests.Add(id);
            return Task.FromResult<List<GameMatch>>([new() { Duration = id == "1" ? 1 : 2 }]);
        };

        await new GamesListViewModel(_api, _settings).LoadDataAsync(useCache: true);
        var page = new GamesListViewModel(_api, _settings);
        await page.LoadDataAsync(useCache: true);
        Assert.Equal("0:01", Assert.Single(page.Games).Duration);
        Assert.Single(requests);
        Bind(2);
        await page.LoadDataAsync(useCache: true);
        Assert.Equal("0:02", Assert.Single(page.Games).Duration);
        Bind(null);
        await page.LoadDataAsync(useCache: true);
        Assert.Empty(page.Games);
        Bind(2);
        await page.LoadDataAsync(useCache: true);
        Assert.Equal(["1", "2", "2"], requests);
    }

    [Fact]
    public async Task History_LateResponseCannotReplaceNewPlayersCache()
    {
        var old = new TaskCompletionSource<List<GameMatch>>();
        _api.History = (_, _) => old.Task;
        var pending = new GamesListViewModel(_api, _settings).LoadDataAsync();
        Bind(2);
        _api.History = (_, _) => Task.FromResult<List<GameMatch>>([new() { Duration = 80 }]);
        await new GamesListViewModel(_api, _settings).LoadDataAsync();
        old.SetResult([]);
        await pending;

        _api.History = (_, _) => throw new InvalidOperationException("应复用新玩家缓存");
        var page = new GamesListViewModel(_api, _settings);
        await page.LoadDataAsync(useCache: true);
        Assert.Equal("1:20", Assert.Single(page.Games).Duration);
    }

    [Fact]
    public async Task History_LeavingPageCancelsSilentlyButTimeoutShowsError()
    {
        var response = new TaskCompletionSource<List<GameMatch>>();
        _api.History = (_, ct) => response.Task.WaitAsync(ct);
        var page = new GamesListViewModel(_api, _settings);
        var pending = page.LoadDataAsync();
        page.OnNavigatedFrom();
        await pending.WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        Assert.False(page.IsLoading);
        Assert.False(page.HasLoadError);

        _api.History = (_, _) => throw new TaskCanceledException();
        await page.LoadDataAsync();
        Assert.True(page.HasLoadError);
    }

    private static Player WithAvatar(long id, string file) =>
        new() { ProfileId = id, Avatars = new PlayerAvatars($"https://example.com/{file}", null, null) };

    [Fact]
    public async Task Profile_ReusesAvatarWhenReturningOrRefreshingSamePlayer()
    {
        var profile = new ProfileViewModel(_settings, new PlayerProfileCache(_settings)) { Player = WithAvatar(1, "a.jpg") };
        try
        {
            var avatar = profile.Avatar;
            Assert.NotNull(avatar);
            await profile.OnNavigatedTo();
            Assert.Same(avatar, profile.Avatar);
            profile.Player = WithAvatar(1, "a.jpg");
            Assert.Same(avatar, profile.Avatar);
        }
        finally
        {
            StrongReferenceMessenger.Default.UnregisterAll(profile);
        }
    }

    [Fact]
    public async Task Profile_CachedSiteUrlCannotRedirectToAnotherHost()
    {
        var cache = new PlayerProfileCache(_settings);
        await cache.SaveAsync(new Player { ProfileId = 1, SiteUrl = "https://example.org/players/1" });

        var restored = await cache.ReadAsync(1);
        Assert.Equal("https://aoe4world.com/players/1", restored?.SafeSiteUrl?.AbsoluteUri);
        Assert.Equal(1, _settings.Writes);
    }

    [Fact]
    public async Task Profile_RestoresSavedDetailsAndPersistsOnlyChangedRatings()
    {
        var player = WithAvatar(1, "a.jpg");
        player.Name = "Player";
        player.Country = "cn";
        player.SteamId = "123";
        player.SiteUrl = "https://aoe4world.com/players/1";
        player.Leaderboards = new()
        {
            ["rm_1v1"] = new ProfileMode("gold_3", 1100),
            ["rm_team"] = new ProfileMode("diamond_2", 1350)
        };
        await new PlayerProfileCache(_settings).SaveAsync(player);
        var cache = new PlayerProfileCache(_settings);
        var profile = new ProfileViewModel(_settings, cache);
        try
        {
            await profile.OnNavigatedTo();
            Assert.Equal(player.Name, profile.Player!.Name);
            Assert.Equal(player.Country, profile.Player.Country);
            Assert.Equal(player.SteamId, profile.SteamIdText);
            Assert.Equal(player.SafeSiteUrl, profile.Player.SafeSiteUrl);
            Assert.Equal(player.AvatarUri, profile.Avatar?.UriSource);
            Assert.Equal(new[] { "1100", "1350" }, profile.Player.Ranks.Select(rank => rank.RatingText));
            var update = new ProfileUpdatedMessage(new LastMatchPlayer
            {
                ProfileId = 1,
                Modes = new() { ["rm_solo"] = new ModeDetail { Rating = 1115 } }
            });
            StrongReferenceMessenger.Default.Send(update);
            StrongReferenceMessenger.Default.Send(update);
            Assert.Equal(2, _settings.Writes);
            var saved = await cache.ReadAsync(1);
            Assert.Equal(new[] { "1115", "1350" }, profile.Player.Ranks.Select(rank => rank.RatingText));
            Assert.Equal(new ProfileMode("gold_3", 1115), saved!.Modes!["rm_solo"]);
            Assert.Equal(new ProfileMode("diamond_2", 1350), saved.Modes["rm_team"]);
        }
        finally
        {
            StrongReferenceMessenger.Default.UnregisterAll(profile);
        }
    }

    [Fact]
    public async Task Profile_CacheIsReplacedOnSwitchAndRemovedOnUnbind()
    {
        var cache = new PlayerProfileCache(_settings);
        await cache.SaveAsync(WithAvatar(1, "a.jpg"));
        Assert.Null(await cache.ReadAsync(2));
        await cache.SaveAsync(WithAvatar(2, "b.jpg"));
        Assert.Null(await cache.ReadAsync(1));
        Assert.NotNull(await cache.ReadAsync(2));
        await cache.SaveAsync(null);
        Assert.Null(await cache.ReadAsync(2));
        Assert.Null(_settings.Snapshot);
    }

    [Fact]
    public async Task Profile_CorruptCacheFallsBackToSavedId()
    {
        _settings.Snapshot = "{";
        var profile = new ProfileViewModel(_settings, new PlayerProfileCache(_settings));
        try
        {
            await profile.OnNavigatedTo();
            Assert.Equal("1", profile.ProfileIdText);
            Assert.False(profile.HasLoadError);
        }
        finally
        {
            StrongReferenceMessenger.Default.UnregisterAll(profile);
        }
    }

    [Fact]
    public async Task Profile_ReopeningUsesSavedIdAndExistingOverlayResponse()
    {
        var profile = new ProfileViewModel(_settings, new PlayerProfileCache(_settings));
        try
        {
            await profile.OnNavigatedTo();
            Assert.Equal("1", profile.ProfileIdText);
            Assert.All(profile.Player!.Ranks, rank => Assert.False(rank.IsRanked));
            var calls = 0;
            _api.Match = (_, _) =>
            {
                calls++;
                return Task.FromResult<LastMatch?>(new LastMatch
                {
                    Teams = [[new LastMatchPlayer { ProfileId = 2 }], [new LastMatchPlayer
                    {
                        ProfileId = 1,
                        Name = "Player",
                        Modes = new() { ["rm_solo"] = new ModeDetail { RankLevel = "gold_3" } }
                    }]]
                });
            };
            using var overlay = new OverlayViewModel(_api, _settings);
            await profile.OnNavigatedTo();
            Assert.Equal(1, calls);
            Assert.Equal("Player", profile.Player.Name);
            Assert.Equal(new ProfileRank(false, "gold", 3), profile.Player.Ranks.First());
        }
        finally
        {
            StrongReferenceMessenger.Default.UnregisterAll(profile);
        }
    }

    [Fact]
    public void Profile_PartialUpdatesKeepOtherRanksAndIgnorePreviousPlayer()
    {
        var profile = new ProfileViewModel(_settings, new PlayerProfileCache(_settings));
        try
        {
            var player = WithAvatar(1, "a.jpg");
            player.Leaderboards = new() { ["rm_team"] = new ProfileMode("diamond_2") };
            profile.Player = player;
            var avatar = profile.Avatar;
            var update = new ProfileUpdatedMessage(new LastMatchPlayer
            {
                ProfileId = 1,
                Modes = new() { ["rm_1v1"] = new ModeDetail { RankLevel = "gold_3" } }
            });
            StrongReferenceMessenger.Default.Send(update);
            Assert.Same(avatar, profile.Avatar);
            Assert.Equal(new[] { "gold", "diamond" }, profile.Player!.Ranks.Select(rank => rank.Tier));
            var cached = profile.Player;
            StrongReferenceMessenger.Default.Send(update);
            Assert.Same(cached, profile.Player);
            Bind(2);
            StrongReferenceMessenger.Default.Send(update);
            Assert.All(profile.Player!.Ranks, rank => Assert.False(rank.IsRanked));
            Bind(null);
            StrongReferenceMessenger.Default.Send(update);
            Assert.Null(profile.Player);
        }
        finally
        {
            StrongReferenceMessenger.Default.UnregisterAll(profile);
        }
    }

    [Fact]
    public void Profile_InvalidatesAvatarOnUrlChangePlayerSwitchAndUnbinding()
    {
        var profile = new ProfileViewModel(_settings, new PlayerProfileCache(_settings)) { Player = WithAvatar(1, "a.jpg") };
        try
        {
            var first = profile.Avatar;
            profile.Player = WithAvatar(1, "b.jpg");
            var updated = profile.Avatar;
            Assert.NotSame(first, updated);
            Assert.Equal("https://example.com/b.jpg", updated?.UriSource?.AbsoluteUri);

            StrongReferenceMessenger.Default.Send(new PlayerChangedMessage(WithAvatar(2, "b.jpg")));
            var second = profile.Avatar;
            Assert.NotNull(second);
            Assert.NotSame(updated, second);
            updated!.Fail();
            Assert.Same(second, profile.Avatar);

            Bind(null);
            Assert.Null(profile.Avatar);
            profile.Player = WithAvatar(2, "b.jpg");
            Assert.NotSame(second, profile.Avatar);
        }
        finally
        {
            StrongReferenceMessenger.Default.UnregisterAll(profile);
        }
    }

    [Fact]
    public void Profile_FailedAvatarRetriesOnlyAfterPlayerUpdate()
    {
        var profile = new ProfileViewModel(_settings, new PlayerProfileCache(_settings)) { Player = WithAvatar(1, "a.jpg") };
        try
        {
            var failed = profile.Avatar;
            Assert.NotNull(failed);
            failed.Fail();
            Assert.Null(profile.Avatar);
            profile.Player = WithAvatar(1, "a.jpg");
            var retry = profile.Avatar;
            Assert.NotNull(retry);
            Assert.NotSame(failed, retry);
            Assert.Same(retry, profile.Avatar);
        }
        finally
        {
            StrongReferenceMessenger.Default.UnregisterAll(profile);
        }
    }

    [Fact]
    public void Profile_CopyValuesFollowPlayerChangesAndUnbinding()
    {
        var profile = new ProfileViewModel(_settings, new PlayerProfileCache(_settings));
        try
        {
            var player = new Player { ProfileId = 12345, SteamId = " 00123456789012345 " };
            StrongReferenceMessenger.Default.Send(new PlayerChangedMessage(player));
            Assert.Equal("12345", profile.ProfileIdText);
            Assert.Equal("00123456789012345", profile.SteamIdText);
            Assert.True(profile.HasSteamId);

            Bind(678);
            Assert.Equal("678", profile.ProfileIdText);
            Assert.Empty(profile.SteamIdText);
            Assert.False(profile.HasSteamId);

            Bind(null);
            Assert.Empty(profile.ProfileIdText);
            Assert.Empty(profile.SteamIdText);
            Assert.False(profile.HasSteamId);
        }
        finally
        {
            StrongReferenceMessenger.Default.UnregisterAll(profile);
        }
    }

    [Fact]
    public void Profile_SwitchingFromIdToNameSearchUpdatesRanks()
    {
        var profile = new ProfileViewModel(_settings, new PlayerProfileCache(_settings));
        try
        {
            var first = JsonSerializer.Deserialize<Player>("""
                {"profile_id":1,"modes":{"rm_solo":{"rank_level":"gold_1"}}}
                """);
            StrongReferenceMessenger.Default.Send(new PlayerChangedMessage(first));
            Assert.Equal(new ProfileRank(false, "gold", 1), profile.Player!.Ranks.First());

            var search = JsonSerializer.Deserialize<PlayerSearchResponse>("""
                {"players":[{"profile_id":2,"leaderboards":{
                    "rm_solo":{"rank_level":"unranked","previous_seasons":[{"rank_level":"gold_1"}]},
                    "rm_team":{"rank_level":"diamond_2"}
                }}]}
                """);
            StrongReferenceMessenger.Default.Send(new PlayerChangedMessage(search!.Players![0]));
            Assert.Equal(2, profile.Player!.ProfileId);
            Assert.Equal(new ProfileRank(true, "diamond", 2), profile.Player.Ranks.Last());
        }
        finally
        {
            StrongReferenceMessenger.Default.UnregisterAll(profile);
        }
    }

    [Fact]
    public async Task Profile_UnbindingIgnoresLateSettingsRead()
    {
        var profile = new ProfileViewModel(_settings, new PlayerProfileCache(_settings));
        try
        {
            var saved = new TaskCompletionSource<string?>();
            _settings.PendingRead = saved.Task;
            var pending = profile.OnNavigatedTo();
            Bind(null);
            saved.SetResult("1");
            await pending;
            Assert.Null(profile.Player);
            Assert.True(profile.ShowNoAccount);
            Assert.False(profile.HasLoadError);
            Assert.False(profile.IsLoading);
        }
        finally
        {
            StrongReferenceMessenger.Default.UnregisterAll(profile);
        }
    }

    [Fact]
    public void Overlay_LateSettingsReadCannotOverridePlayerChange()
    {
        var saved = new TaskCompletionSource<string?>();
        _settings.PendingRead = saved.Task;
        var requests = new List<string>();
        _api.Match = (id, _) =>
        {
            requests.Add(id);
            return Task.FromResult<LastMatch?>(null);
        };
        using var overlay = new OverlayViewModel(_api, _settings);
        Bind(2);
        saved.SetResult("1");
        Assert.Equal("2", Assert.Single(requests));
    }

    [Fact]
    public void Overlay_DisposeCancelsPendingRefreshAndUnsubscribes()
    {
        var pending = new TaskCompletionSource<LastMatch?>();
        var requests = new List<CancellationToken>();
        _api.Match = (_, ct) =>
        {
            requests.Add(ct);
            return pending.Task;
        };
        using var overlay = new OverlayViewModel(_api, _settings);
        var timer = Assert.IsType<DispatcherQueueTimer>(DispatcherQueue.LastTimer);
        overlay.Dispose();
        pending.SetResult(new LastMatch());
        Bind(2);
        Assert.True(Assert.Single(requests).IsCancellationRequested);
        Assert.False(timer.IsRunning);
        Assert.Null(overlay.CurrentMatch);
        Assert.False(StrongReferenceMessenger.Default.IsRegistered<PlayerChangedMessage>(overlay));
    }

    [Fact]
    public void Overlay_SwitchingBackToSameIdRejectsEarlierRequests()
    {
        var first = new TaskCompletionSource<LastMatch?>();
        var second = new TaskCompletionSource<LastMatch?>();
        var latest = new TaskCompletionSource<LastMatch?>();
        _api.Match = (_, _) => first.Task;
        using var overlay = new OverlayViewModel(_api, _settings);
        _api.Match = (_, _) => second.Task;
        Bind(2);
        _api.Match = (_, _) => latest.Task;
        Bind(1);

        first.SetResult(new LastMatch { GameId = 10 });
        Assert.Null(overlay.CurrentMatch);
        Assert.True(overlay.IsLoading);
        latest.SetResult(new LastMatch { GameId = 30 });
        second.SetException(new HttpRequestException());
        Assert.Equal(30, overlay.CurrentMatch?.GameId);
        Assert.Empty(overlay.StatusMessage);
        Assert.False(overlay.IsLoading);
    }

    [Fact]
    public void Overlay_RefreshFailureKeepsMatchUntilRecoveryOrNoMatch()
    {
        _api.Match = (_, _) => throw new HttpRequestException();
        using var overlay = new OverlayViewModel(_api, _settings);
        var timer = Assert.IsType<DispatcherQueueTimer>(DispatcherQueue.LastTimer);
        Assert.Equal("Overlay_LoadFailed", overlay.StatusMessage);
        var match = new LastMatch { GameId = 10 };
        _api.Match = (_, _) => Task.FromResult<LastMatch?>(match);
        timer.Fire();
        Assert.Empty(overlay.StatusMessage);
        _api.Match = (_, _) => throw new TaskCanceledException();
        timer.Fire();
        Assert.Same(match, overlay.CurrentMatch);
        Assert.Equal("Overlay_Stale", overlay.StatusMessage);
        _api.Match = (_, _) => Task.FromResult<LastMatch?>(null);
        timer.Fire();
        Assert.Null(overlay.CurrentMatch);
        Assert.Equal("Overlay_NoMatch", overlay.StatusMessage);
    }

    [Fact]
    public void Overlay_SkipsOverlappingTicksAndStopsWhenUnbound()
    {
        var pending = new TaskCompletionSource<LastMatch?>();
        var calls = 0;
        CancellationToken token = default;
        _api.Match = (_, ct) =>
        {
            calls++;
            token = ct;
            return pending.Task;
        };
        using var overlay = new OverlayViewModel(_api, _settings);
        var timer = Assert.IsType<DispatcherQueueTimer>(DispatcherQueue.LastTimer);
        timer.Fire();
        Assert.Equal(1, calls);
        Bind(null);
        Assert.True(token.IsCancellationRequested);
        Assert.False(timer.IsRunning);
        pending.SetResult(new LastMatch());
        Assert.Null(overlay.CurrentMatch);
        Assert.Equal("Overlay_Unbound", overlay.StatusMessage);
        Bind(2);
        Assert.True(timer.IsRunning);
        Assert.Equal(2, calls);
    }

    private sealed class SavedProfile : ILocalSettingsService
    {
        public string? Id { get; set; } = "1";
        public Task<string?>? PendingRead { get; set; }
        public string? Snapshot { get; set; }
        public int Writes { get; private set; }

        public Task<T?> ReadSettingAsync<T>(string key)
        {
            if (key == "SavedPlayerProfile")
            {
                return Task.FromResult(Snapshot == null ? default : Newtonsoft.Json.JsonConvert.DeserializeObject<T>(Snapshot));
            }
            Assert.Equal("SavedProfileId", key);
            return (Task<T?>)(object)(PendingRead ?? Task.FromResult(Id));
        }
        public Task SaveSettingAsync<T>(string key, T value)
        {
            Assert.Equal("SavedPlayerProfile", key);
            Snapshot = Newtonsoft.Json.JsonConvert.SerializeObject(value);
            Writes++;
            return Task.CompletedTask;
        }

        public Task RemoveSettingAsync(string key)
        {
            Assert.Equal("SavedPlayerProfile", key);
            Snapshot = null;
            return Task.CompletedTask;
        }
    }

    private sealed class TestApi : IAoe4ApiService
    {
        public Func<string, CancellationToken, Task<List<GameMatch>>> History { get; set; } = null!;
        public Func<string, CancellationToken, Task<LastMatch?>> Match { get; set; } = null!;

        public Task<Player?> GetPlayerAsync(string profileId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Player?> SearchPlayerAsync(string query, CancellationToken ct) => throw new NotSupportedException();
        public Task<List<GameMatch>> GetMatchHistoryAsync(string profileId, int limit, CancellationToken ct) => History(profileId, ct);
        public Task<LastMatch?> GetLastMatchAsync(string profileId, CancellationToken ct) => Match(profileId, ct);
    }
}
