using Windows.UI;

namespace Aoe4OverlayWinUI3.Models;

public sealed record OverlayColors
{
    public Color Background { get; init; } = Color.FromArgb(128, 0, 0, 0);
    public Color Text { get; init; } = Microsoft.UI.Colors.White;
    public Color Rating { get; init; } = Microsoft.UI.Colors.Orange;
    public Color Mmr { get; init; } = Color.FromArgb(179, 255, 255, 255);
}
