using Aoe4OverlayWinUI3.Core.Models;

namespace Aoe4OverlayWinUI3.Messages;

// null 表示已解除本地绑定。
public record PlayerChangedMessage(Player? Value);

// 仅更新当前玩家的资料，不触发重新绑定或刷新对局。
public record ProfileUpdatedMessage(LastMatchPlayer Value);
