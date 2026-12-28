using Aoe4OverlayWinUI3.ViewModels;

using Aoe4OverlayWinUI3.Helpers;
using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Navigation;
using System.Numerics;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI.ViewManagement;

namespace Aoe4OverlayWinUI3.Views;

public sealed partial class ProfilePage : Page
{
    private const string CopyGlyph = "\uE8C8";
    private const string SuccessGlyph = "\uE73E";
    private readonly Dictionary<FontIcon, CancellationTokenSource> _copyFeedback = new();

    public ProfileViewModel ViewModel
    {
        get;
    }

    public ProfilePage()
    {
        ViewModel = App.GetService<ProfileViewModel>();
        InitializeComponent();
    }

    public static string GetModeName(bool isTeam) =>
        (isTeam ? "Profile_Rank_Team" : "Profile_Rank_Solo").GetLocalized();

    public static string UnrankedText => "Profile_Unranked".GetLocalized();

    public static string GetRankName(bool isTeam, string tier, string division, string ratingText) =>
        string.IsNullOrEmpty(ratingText)
            ? $"{GetModeName(isTeam)} · {UnrankedText}"
            : $"{GetModeName(isTeam)} · {("Profile_Rank_" + tier).GetLocalized()} {division} · {ratingText}";

    public static bool CanCopy(string? id) => !string.IsNullOrWhiteSpace(id);

    // 改为 true 可恢复 1 DIP 的黑色描边，描边和阴影的不透明度分别控制。
    private static readonly bool ShowRankOutline = true;

    /// <summary>
    /// 徽章加载后，按实际显示尺寸为图案和顶部星星生成投影，可选叠加描边。
    /// </summary>
    private void OnRankLoaded(object sender, RoutedEventArgs e)
    {
        var image = (Image)sender;
        // 单排和组排共用模板，从当前徽章所在的模板实例中查找对应的效果层。
        var host = (Border)image.FindName("RankEffects");
        // 同一控件可能多次触发 Loaded，已有视觉对象时直接复用。
        if (ElementCompositionPreview.GetElementChildVisual(host) != null)
        {
            return;
        }

        var compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
        // 取 SVG 实际渲染出的透明度作为蒙版，让投影跟随图案轮廓，忽略矩形画布的透明区域。
        var surface = compositor.CreateVisualSurface();
        surface.SourceVisual = ElementCompositionPreview.GetElementVisual(image);
        surface.SourceSize = image.ActualSize;
        // 蒙版随目标图层缩放，供放大的阴影和原尺寸的描边共用。
        var mask = compositor.CreateSurfaceBrush(surface);
        mask.Stretch = CompositionStretch.Fill;

        // 阴影大小为徽章的 110%。改为 1.0f 即可让两者等大，不改变原图和描边。
        const float shadowScale = 1.10f;
        var shadow = compositor.CreateDropShadow();
        shadow.Mask = mask;
        shadow.Color = Microsoft.UI.Colors.Black;
        shadow.Opacity = 0.35f; // 不透明度范围为 0～1，0.35 对应 65% 透明度。
        // 每英寸 72 磅、96 DIP，10 磅约为 13.33 DIP。半径越大，阴影边缘越柔和。
        shadow.BlurRadius = 10f * 96 / 72;
        // 零偏移表示居中投影。需要移动时，X 正值向右，Y 正值向下。
        shadow.Offset = Vector3.Zero;

        // 阴影放在底层，开启描边时只在它上方叠加轮廓。
        var effects = compositor.CreateContainerVisual();
        var shadowLayer = compositor.CreateSpriteVisual();
        shadowLayer.Size = image.ActualSize * shadowScale;
        // 将放大后多出的宽高平分到两侧，避免阴影中心随缩放向右下方偏移。
        shadowLayer.Offset = new Vector3((image.ActualSize - shadowLayer.Size) / 2, 0);
        shadowLayer.Shadow = shadow;
        effects.Children.InsertAtBottom(shadowLayer);

        if (ShowRankOutline)
        {
            // 用纯黑色填充蒙版，保留原图中星星与徽章之间的空隙。
            var brush = compositor.CreateMaskBrush();
            brush.Mask = mask;
            brush.Source = compositor.CreateColorBrush(Microsoft.UI.Colors.Black);
            // 在容器上统一设置不透明度，避免四层描边重叠的位置颜色更深。
            var outline = compositor.CreateContainerVisual();
            outline.Opacity = 0.55f;
            // 将蒙版向四周各偏移一个有效像素，原图覆盖中间区域。
            foreach (var offset in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY })
            {
                var layer = compositor.CreateSpriteVisual();
                layer.Size = image.ActualSize;
                layer.Offset = offset;
                layer.Brush = brush;
                outline.Children.InsertAtTop(layer);
            }
            effects.Children.InsertAtTop(outline);
        }
        // 将组合好的效果挂到 XAML 中的 RankEffects，原始 SVG 仍由上层 Image 显示。
        ElementCompositionPreview.SetElementChildVisual(host, effects);
    }

    private async void OnCopyId(object sender, RoutedEventArgs e)
    {
        if (sender is not SettingsCard { Content: string id, ActionIcon: FontIcon icon } || !CanCopy(id))
        {
            return;
        }

        var copied = false;
        try
        {
            var data = new DataPackage();
            data.SetText(id);
            copied = Clipboard.SetContentWithOptions(data, null);
        }
        catch (Exception)
        {
            // 剪贴板被占用时允许用户重试。
        }

        // 每个图标独立计时，重复点击时让最后一次复制决定反馈状态。
        if (_copyFeedback.Remove(icon, out var previous))
        {
            previous.Cancel();
        }
        using var feedback = new CancellationTokenSource();
        _copyFeedback[icon] = feedback;
        try
        {
            var animate = new UISettings().AnimationsEnabled;
            await ChangeIconAsync(icon, copied ? SuccessGlyph : "\uE7BA", animate, feedback.Token);
            await Task.Delay(1500, feedback.Token);
            await ChangeIconAsync(icon, CopyGlyph, animate, feedback.Token);
        }
        catch (OperationCanceledException) when (feedback.IsCancellationRequested)
        {
        }
        finally
        {
            if (!feedback.IsCancellationRequested)
            {
                _copyFeedback.Remove(icon);
            }
        }
    }

    private async Task ChangeIconAsync(FontIcon icon, string glyph, bool animate, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (animate)
        {
            icon.CenterPoint = new Vector3((float)icon.ActualWidth / 2, (float)icon.ActualHeight / 2, 0);
            var fadeOut = TimeSpan.FromMilliseconds(83);
            SetTransition(icon, fadeOut);
            icon.Opacity = 0;
            icon.Scale = new Vector3(0.8f, 0.8f, 1);
            await Task.Delay(fadeOut, token);
            token.ThrowIfCancellationRequested();
        }

        var fadeIn = TimeSpan.FromMilliseconds(167);
        ShowIcon(icon, glyph, animate ? fadeIn : null);
        if (animate)
        {
            await Task.Delay(fadeIn, token);
        }
    }

    private void ShowIcon(FontIcon icon, string glyph, TimeSpan? duration)
    {
        SetTransition(icon, duration);
        icon.Glyph = glyph;
        icon.Style = glyph == SuccessGlyph ? (Style)Resources["CopySuccessIconStyle"] : null;
        icon.Opacity = 1;
        icon.Scale = Vector3.One;
    }

    private static void SetTransition(FontIcon icon, TimeSpan? duration)
    {
        icon.OpacityTransition = duration is { } fade ? new ScalarTransition { Duration = fade } : null;
        icon.ScaleTransition = duration is { } scale ? new Vector3Transition { Duration = scale } : null;
    }

    protected async override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.OnNavigatedTo();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        foreach (var (icon, feedback) in _copyFeedback)
        {
            feedback.Cancel();
            ShowIcon(icon, CopyGlyph, null);
        }
        _copyFeedback.Clear();
        ViewModel.CancelLoad();
        base.OnNavigatedFrom(e);
    }
}
