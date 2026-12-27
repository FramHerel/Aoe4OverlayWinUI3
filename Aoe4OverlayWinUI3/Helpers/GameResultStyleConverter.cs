using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace Aoe4OverlayWinUI3.Helpers;

/// <summary>
/// 仅为胜负和分数涨跌指定样式，未知结果和无变化的分数沿用表格的文字颜色。
/// </summary>
public class GameResultStyleConverter : IValueConverter
{
    public Style PositiveStyle { get; set; } = null!;
    public Style NegativeStyle { get; set; } = null!;

    public object? Convert(object value, Type targetType, object parameter, string language)
    {
        return value switch
        {
            true => PositiveStyle,
            false => NegativeStyle,
            _ => null,
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}
