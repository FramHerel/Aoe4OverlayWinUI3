using Aoe4OverlayWinUI3.Core.Models;

namespace Aoe4OverlayWinUI3.Messages;

// null 表示已解除本地绑定。
public record PlayerChangedMessage(Player? Value);
