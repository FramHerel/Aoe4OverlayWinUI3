using Aoe4OverlayWinUI3.Contracts.Services;
using Aoe4OverlayWinUI3.Core.Models;

namespace Aoe4OverlayWinUI3.Services;

public sealed class PlayerProfileCache(ILocalSettingsService settings)
{
    private const string CacheKey = "SavedPlayerProfile";
    private readonly SemaphoreSlim _writes = new(1, 1);

    // 只保存资料页需要的字段，避免序列化计算属性和其他游戏模式。
    private sealed record Snapshot(long ProfileId, string Name, string? SteamId, string Country,
        string SiteUrl, PlayerAvatars? Avatars, ProfileMode? Solo, ProfileMode? Team);

    public async Task<Player?> ReadAsync(long profileId)
    {
        try
        {
            var saved = await settings.ReadSettingAsync<Snapshot>(CacheKey);
            if (saved == null || saved.ProfileId != profileId) return null;

            return new Player
            {
                ProfileId = saved.ProfileId,
                Name = saved.Name,
                SteamId = saved.SteamId,
                Country = saved.Country,
                SiteUrl = saved.SiteUrl,
                Avatars = saved.Avatars,
                Modes = new() { ["rm_solo"] = saved.Solo, ["rm_team"] = saved.Team }
            };
        }
        catch (Exception)
        {
            // 缓存损坏时仍可使用独立保存的绑定 ID。
            return null;
        }
    }

    public async Task SaveAsync(Player? player)
    {
        // 串行写入，避免旧对局的异步保存覆盖之后的切换或解绑。
        await _writes.WaitAsync();
        try
        {
            if (player == null)
            {
                await settings.RemoveSettingAsync(CacheKey);
                return;
            }

            var modes = player.Modes ?? player.Leaderboards;
            var snapshot = new Snapshot(player.ProfileId, player.Name, player.SteamId, player.Country,
                player.SiteUrl, player.Avatars,
                modes?.GetValueOrDefault("rm_solo") ?? modes?.GetValueOrDefault("rm_1v1"),
                modes?.GetValueOrDefault("rm_team"));
            await settings.SaveSettingAsync(CacheKey, snapshot);
        }
        catch (Exception)
        {
            // 缓存写入失败不影响已完成的绑定和内存中的资料。
        }
        finally
        {
            _writes.Release();
        }
    }
}
