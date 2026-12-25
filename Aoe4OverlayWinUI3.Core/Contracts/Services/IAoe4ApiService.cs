using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Aoe4OverlayWinUI3.Core.Models;

namespace Aoe4OverlayWinUI3.Core.Contracts.Services;

public interface IAoe4ApiService
{
    // 根据 ProfileId 获取单个玩家信息
    Task<Player?> GetPlayerAsync(string profileId);

    // 设置页搜索需要区分无匹配结果（null）与请求失败（抛出异常）。
    Task<Player?> SearchPlayerAsync(string query);

    // 获取比赛历史：请求失败时抛出异常，正常但无对局时返回空列表
    Task<List<GameMatch>> GetMatchHistoryAsync(string profileId, int limit);

    // 暂无对局返回 null，请求失败、响应异常或取消时抛出异常。
    Task<LastMatch?> GetLastMatchAsync(string profileId, CancellationToken ct = default);
}
