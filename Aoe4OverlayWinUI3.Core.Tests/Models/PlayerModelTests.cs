using System.Text.Json;
using System.Text.Json.Serialization;
using Aoe4OverlayWinUI3.Core.Models;
using Xunit;

namespace Aoe4OverlayWinUI3.Core.Tests.Models;

public class PlayerModelTests
{
    [Theory]
    [InlineData("https://aoe4world.com/players/123")]
    [InlineData("http://aoe4world.com/players/123")]
    [InlineData("https://aoe4world.com.example.org/players/123")]
    [InlineData("file:///profile")]
    [InlineData("")]
    public void SafeSiteUrl_UsesOfficialProfileForCurrentId(string siteUrl)
    {
        var player = new Player { ProfileId = 123, SiteUrl = siteUrl };
        Assert.Equal("https://aoe4world.com/players/123", player.SafeSiteUrl?.AbsoluteUri);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void SafeSiteUrl_RequiresPositiveProfileId(long id)
    {
        var player = new Player { ProfileId = id, SiteUrl = "https://aoe4world.com/players/123" };
        Assert.Null(player.SafeSiteUrl);
    }

    [Fact]
    public void AvatarUri_PrefersFullSizeFromPlayerDetails()
    {
        var player = JsonSerializer.Deserialize<Player>("""
            {"avatars":{"small":"https://example.com/s.jpg","medium":"https://example.com/m.jpg","full":"https://example.com/f.jpg"}}
            """)!;

        Assert.Equal("https://example.com/f.jpg", player.AvatarUri?.AbsoluteUri);
    }

    [Fact]
    public void AvatarUri_UsesMediumFromSearchWhenFullIsInvalid()
    {
        var search = JsonSerializer.Deserialize<PlayerSearchResponse>("""
            {"players":[{"avatars":{"full":"invalid","medium":"https://example.com/m.jpg","small":"https://example.com/s.jpg"}}]}
            """)!;

        Assert.Equal("https://example.com/m.jpg", Assert.Single(search.Players!).AvatarUri?.AbsoluteUri);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("file:///avatar.jpg")]
    [InlineData("http://example.com/image.jpg")]
    [InlineData("https://user@example.com/image.jpg")]
    public void AvatarUri_SkipsMissingAndUnsupportedAddresses(string? value)
    {
        var player = new Player();
        Assert.Null(player.AvatarUri);
        player.Avatars = new PlayerAvatars(value, null, null);
        Assert.Null(player.AvatarUri);
        player.Avatars = new PlayerAvatars(value, null, "https://example.com/s.jpg");
        Assert.Equal("https://example.com/s.jpg", player.AvatarUri?.AbsoluteUri);
    }

    [Fact]
    public void Ranks_ReadsSoloAndTeamInDisplayOrder()
    {
        var player = JsonSerializer.Deserialize<Player>("""
            {"modes":{
                "rm_team":{"rank_level":"conqueror_3"},
                "rm_solo":{"rank_level":"gold_2"},
                "rm_1v1":{"rank_level":"silver_1"}
            }}
            """)!;

        Assert.Collection(player.Ranks,
            solo => Assert.Equal("ms-appx:///Assets/Ranks/solo_gold_2.svg", solo.IconUri.AbsoluteUri),
            team => Assert.Equal("ms-appx:///Assets/Ranks/team_conqueror_3.svg", team.IconUri.AbsoluteUri));
    }

    [Theory]
    [InlineData("bronze_1", "bronze")]
    [InlineData("silver_1", "silver")]
    [InlineData("platinum_1", "platinum")]
    [InlineData("diamond_1", "diamond")]
    public void Ranks_FallsBackToSoloAlias(string level, string tier)
    {
        var player = new Player { Modes = new() { ["rm_1v1"] = new ProfileMode(level) } };
        Assert.Equal(new ProfileRank(false, tier, 1), player.Ranks.First());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unranked")]
    [InlineData("unknown_1")]
    [InlineData("gold_4")]
    public void Ranks_ShowsUnrankedWhenRatingOrRankIsMissing(string? level)
    {
        var player = new Player();
        Assert.Equal(new[] { false, true }, player.Ranks.Select(rank => rank.IsTeam));
        player.Modes = new() { ["rm_team"] = new ProfileMode(level, 1200), ["rm_solo"] = new ProfileMode("gold_3") };
        Assert.All(player.Ranks, rank =>
        {
            Assert.False(rank.IsRanked);
            Assert.Empty(rank.RatingText);
        });
    }

    // 数据模型单元测试
    [Fact]
    public void Player_ShouldParseBasicJsonCorrectly()
    {
        // 示例字符串
        var json = @"{""name"":""炽焰咆哮虎"",""profile_id"":4635035,""steam_id"":""76561198325518070"",""site_url"":""http://aoe4world.com/players/4635035"",""country"":""cn""}";

        // 执行 (Act)
        var player = JsonSerializer.Deserialize<Player>(json);

        // 断言 (Assert)
        Assert.NotNull(player);
        Assert.Equal("炽焰咆哮虎", player.Name);
        Assert.Equal(4635035, player.ProfileId);
        Assert.Equal("76561198325518070", player.SteamId);
        Assert.Equal("http://aoe4world.com/players/4635035", player.SiteUrl);
        Assert.Equal("cn", player.Country);
    }

    // 缺失 SteamId 字段的情况
    [Fact]
    public void Player_ShouldHandleMissingFieldsGracefully()
    {
        var json = @"{""name"":""炽焰咆哮虎"",""profile_id"":4635035,""steam_id"":"""",""site_url"":""http://aoe4world.com/players/4635035"",""country"":""cn""}";

        var player = JsonSerializer.Deserialize<Player>(json);

        Assert.NotNull(player);
        Assert.Equal(string.Empty, player.SteamId);
    }
}
