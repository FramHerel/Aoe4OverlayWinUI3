using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Aoe4OverlayWinUI3.Core.Contracts.Services;
using Aoe4OverlayWinUI3.Core.Models;

namespace Aoe4OverlayWinUI3.Core.Services;

public class Aoe4ApiService:IAoe4ApiService
{
    private readonly HttpClient _httpClient;
    // API 基础路径
    private const string BaseUrl = "https://aoe4world.com/api/v0/";

    // 构造函数，注入 HttpClient
    public Aoe4ApiService(HttpClient httpClient)
    {
        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri(BaseUrl);
    }

    // 获取玩家信息
    public async Task<Player?> GetPlayerAsync(string query)
    {
        try
        {
            return await SearchPlayerAsync(query);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"GetPlayerAsync Error: {ex.Message}");
            return null;
        }
    }

    // 数字输入优先按 ID 查询，仅在 ID 不存在时按名称搜索。
    public async Task<Player?> SearchPlayerAsync(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        if (long.TryParse(query, out _))
        {
            using var response = await _httpClient.GetAsync($"players/{query}");
            if (response.StatusCode != System.Net.HttpStatusCode.NotFound)
            {
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadFromJsonAsync<Player>() ?? throw new JsonException();
            }
        }

        var result = await _httpClient.GetFromJsonAsync<PlayerSearchResponse>($"players/search?query={Uri.EscapeDataString(query)}");
        var players = result?.Players ?? throw new JsonException();
        return players.FirstOrDefault();
    }

    // 获取玩家比赛历史 GamesList 页
    // 注意：请求失败（网络异常、非 2xx 状态码、JSON 解析失败）时直接抛出异常，
    // 由调用方区分“请求失败”与“确实没有比赛”（后者返回空列表）
    public async Task<List<GameMatch>> GetMatchHistoryAsync(string profileId, int limit)
    {
        // 请求玩家比赛历史的 API
        var url = $"{BaseUrl}players/{profileId}/games?limit={limit}";
        // 解析 JSON 响应
        var response = await _httpClient.GetFromJsonAsync<GamesResponse>(url);

        // 返回数据，如果为 null 则返回空列表，防止 ViewModel 报错
        return response?.Games ?? new List<GameMatch>();
    }

    // 获取 LastMatch 的数据，也即 Overlay 上的数据
    public async Task<LastMatch?> GetLastMatchAsync(string profileId, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(profileId)) return null;
        try
        {
            // 发起请求
            var response = await _httpClient.GetAsync($"{BaseUrl}players/{profileId}/games/last", ct);

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return null;
            }

            // 确保其他非成功状态码抛出异常
            response.EnsureSuccessStatusCode();

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var match = await response.Content.ReadFromJsonAsync<LastMatch>(options, ct);

            if (match?.Teams != null)
            {
                foreach (var team in match.Teams)
                {
                    foreach (var player in team)
                    {
                        player.SyncActiveStats(match.Kind);
                    }
                }
            }
            return match;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[API Error] Cannot get the last game: {ex.Message}");
            return null;
        }
    }

}
