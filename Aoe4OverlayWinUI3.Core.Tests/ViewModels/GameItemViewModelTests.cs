using System.Text.Json;
using Aoe4OverlayWinUI3.Core.Models;
using Aoe4OverlayWinUI3.ViewModels;

namespace Aoe4OverlayWinUI3.Core.Tests.ViewModels;

public sealed class GameItemViewModelTests
{
    [Theory]
    [InlineData(12, "+12", true)]
    [InlineData(-8, "-8", false)]
    [InlineData(0, "0", null)]
    [InlineData(null, "—", null)]
    public void RatingChange_UsesCurrentPlayersRatingDiff(int? diff, string expected, bool? isGain)
    {
        var json = $$$"""
            {
              "teams": [
                [{"player":{"profile_id":1,"rating_diff":17}}],
                [{"player":{"profile_id":2,"rating_diff":{{{JsonSerializer.Serialize(diff)}}},"mmr_diff":9}}]
              ]
            }
            """;
        var match = JsonSerializer.Deserialize<GameMatch>(json)!;

        var item = new GameItemViewModel(match, "2");
        Assert.Equal(expected, item.RatingChange);
        Assert.Equal(isGain, item.IsRatingGain);
    }

    [Fact]
    public void RatingChange_ShowsDashWhenPlayerIsMissing()
    {
        Assert.Equal("—", new GameItemViewModel(new GameMatch(), "2").RatingChange);
    }
}
