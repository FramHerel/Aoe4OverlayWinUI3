using System.Text.Json.Serialization;

namespace Aoe4OverlayWinUI3.Core.Models;

public class Player
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("profile_id")]
    public long ProfileId
    {
        get; set;
    }

    [JsonPropertyName("steam_id")]
    public string? SteamId { get; set; } = string.Empty;

    [JsonPropertyName("site_url")]
    public string SiteUrl { get; set; } = string.Empty;

    [JsonPropertyName("country")]
    public string Country { get; set; } = string.Empty;

    [JsonPropertyName("avatars")]
    public PlayerAvatars? Avatars { get; set; }

    [JsonIgnore]
    public Uri? AvatarUri => GetAvatarUri(Avatars?.Full)
        ?? GetAvatarUri(Avatars?.Medium)
        ?? GetAvatarUri(Avatars?.Small);

    private static Uri? GetAvatarUri(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            && uri.Host.Length > 0 && uri.UserInfo.Length == 0 ? uri : null;

    [JsonPropertyName("modes")]
    public Dictionary<string, ProfileMode?>? Modes { get; set; }

    // 按名称搜索时，同一组排位数据位于 leaderboards。
    [JsonPropertyName("leaderboards")]
    public Dictionary<string, ProfileMode?>? Leaderboards { get; set; }

    [JsonIgnore]
    public IEnumerable<ProfileRank> Ranks
    {
        get
        {
            var modes = Modes ?? Leaderboards;
            var solo = modes?.GetValueOrDefault("rm_solo") ?? modes?.GetValueOrDefault("rm_1v1");
            yield return ProfileRank.Parse(solo, false);
            yield return ProfileRank.Parse(modes?.GetValueOrDefault("rm_team"), true);
        }
    }

    [JsonIgnore]
    public Uri? SafeSiteUrl => ProfileId > 0 ? new Uri($"https://aoe4world.com/players/{ProfileId}") : null;
}

public sealed record PlayerAvatars(
    [property: JsonPropertyName("full")] string? Full,
    [property: JsonPropertyName("medium")] string? Medium,
    [property: JsonPropertyName("small")] string? Small);

public sealed record ProfileMode(
    [property: JsonPropertyName("rank_level")] string? RankLevel,
    [property: JsonPropertyName("rating")] int? Rating = null);

public sealed record ProfileRank(bool IsTeam, string Tier, int Level, int? Rating = null)
{
    public bool IsRanked => Rating.HasValue && Level > 0;

    public bool IsUnranked => !IsRanked;

    public string RatingText => IsRanked ? Rating.GetValueOrDefault().ToString() : string.Empty;

    public string Division => Level switch { 1 => "I", 2 => "II", 3 => "III", _ => "" };

    public Uri IconUri => new($"ms-appx:///Assets/Ranks/{(IsTeam ? "team" : "solo")}_{Tier}_{Level}.svg");

    internal static ProfileRank Parse(ProfileMode? mode, bool isTeam)
    {
        var parts = mode?.RankLevel?.ToLowerInvariant().Split('_');
        if (parts == null || parts[0] is not ("bronze" or "silver" or "gold" or "platinum" or "diamond" or "conqueror"))
        {
            return new ProfileRank(isTeam, string.Empty, 0);
        }

        return parts is [_, "1" or "2" or "3"]
            ? new ProfileRank(isTeam, parts[0], int.Parse(parts[1]), mode?.Rating)
            : new ProfileRank(isTeam, string.Empty, 0);
    }
}
