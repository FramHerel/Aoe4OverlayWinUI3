using Aoe4OverlayWinUI3.Contracts.Services;
using Aoe4OverlayWinUI3.Models;
using Aoe4OverlayWinUI3.ViewModels;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Aoe4OverlayWinUI3.Views;
/// <summary>
/// An empty window that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class OverlayWindow : WindowEx
{
    private readonly IThemeSelectorService _themeSelectorService;

    public OverlayViewModel ViewModel
    {
        get;
    }
    public OverlayWindow(OverlayViewModel viewModel, IThemeSelectorService themeSelectorService)
    {
        ViewModel = viewModel;
        _themeSelectorService = themeSelectorService;

        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(CustomTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Collapsed;
        RootGrid.SizeChanged += (s, e) => UpdateDragRegion();
        ApplyRequestedTheme(_themeSelectorService.Theme);
        _themeSelectorService.ThemeChanged += OnThemeChanged;
        Closed += OnClosed;

    }

    public void ShowEditModeBorder(bool visible) => EditModeBorder.Opacity = visible ? 1 : 0;

    public void ApplyTextColors(OverlayColors colors)
    {
        SetColor("OverlayTextBrush", colors.Text);
        SetColor("OverlayRatingBrush", colors.Rating);
        SetColor("OverlayMmrBrush", colors.Mmr);

        void SetColor(string key, Windows.UI.Color color)
        {
            var brush = (SolidColorBrush)RootGrid.Resources[key];
            if (brush.Color != color)
            {
                brush.Color = color;
            }
        }
    }

    private void OnThemeChanged(object? sender, ElementTheme theme)
    {
        ApplyRequestedTheme(theme);
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _themeSelectorService.ThemeChanged -= OnThemeChanged;

        // OverlayWindow 与 OverlayViewModel 都是 transient：每次打开覆盖层都会创建新实例。
        // 窗口关闭是 ViewModel 生命周期的明确终点，因此在这里集中释放其消息订阅、
        // 刷新定时器和未完成请求，防止反复打开覆盖层后残留旧实例。
        ViewModel.Dispose();
        Closed -= OnClosed;
    }

    private void ApplyRequestedTheme(ElementTheme theme)
    {
        if (RootGrid.DispatcherQueue.HasThreadAccess)
        {
            RootGrid.RequestedTheme = theme;
            return;
        }

        RootGrid.DispatcherQueue.TryEnqueue(() =>
        {
            RootGrid.RequestedTheme = theme;
        });
    }

    // 在窗口加载完成后设置拖拽区域
    private void UpdateDragRegion()
    {
        // 获取当前窗口的缩放比例（DPI）
        double scaleAdjustment = GetRasterizationScale();

        int width = (int)(RootGrid.ActualWidth * scaleAdjustment);
        int height = (int)(RootGrid.ActualHeight * scaleAdjustment);

        RectInt32 dragRect;
        dragRect.X = 0;
        dragRect.Y = 0;
        dragRect.Width = width;
        dragRect.Height = height;

        AppWindow.TitleBar.SetDragRectangles([dragRect]);
    }

    // 在窗口大小改变时更新拖拽区域
    private double GetRasterizationScale()
    {
        return RootGrid.XamlRoot?.RasterizationScale ?? 1.0;
    }

    // 背板风格
    public partial class BlurredBackdrop : CompositionBrushBackdrop
    {
        protected override Windows.UI.Composition.CompositionBrush CreateBrush(Windows.UI.Composition.Compositor compositor)
            => compositor.CreateHostBackdropBrush();
    }
}
