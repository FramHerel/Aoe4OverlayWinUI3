using Aoe4OverlayWinUI3.Contracts.Services;
using Aoe4OverlayWinUI3.Helpers;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Composition.SystemBackdrops;

namespace Aoe4OverlayWinUI3.Services;

public class ThemeSelectorService : IThemeSelectorService
{
    private const string SettingsKey = "AppBackgroundRequestedTheme";
    private const string MainBackdropKey = "MainWindowBackdropIndex";

    public int MainBackdropIndex { get; private set; }

    public event EventHandler<ElementTheme>? ThemeChanged;

    public ElementTheme Theme { get; set; } = ElementTheme.Default;

    private readonly ILocalSettingsService _localSettingsService;

    public ThemeSelectorService(ILocalSettingsService localSettingsService)
    {
        _localSettingsService = localSettingsService;
    }

    public async Task InitializeAsync()
    {
        Theme = await LoadThemeFromSettingsAsync();
        var index = await _localSettingsService.ReadSettingAsync<int?>(MainBackdropKey);
        // 旧版轻薄亚克力选项沿用普通亚克力。
        MainBackdropIndex = index switch
        {
            1 => 1,
            2 or 3 => 2,
            _ => 0
        };
    }

    public async Task SetMainBackdropAsync(int index)
    {
        if (index is < 0 or > 2 || index == MainBackdropIndex)
        {
            return;
        }

        ApplyMainBackdrop(index);
        await _localSettingsService.SaveSettingAsync(MainBackdropKey, index);
    }

    private void ApplyMainBackdrop(int index)
    {
        App.MainWindow.SystemBackdrop = index switch
        {
            1 => new MicaBackdrop { Kind = MicaKind.BaseAlt },
            2 => new DesktopAcrylicBackdrop(),
            _ => new MicaBackdrop()
        };
        MainBackdropIndex = index;
    }

    public async Task SetThemeAsync(ElementTheme theme)
    {
        Theme = theme;

        await SetRequestedThemeAsync();
        await SaveThemeInSettingsAsync(Theme);
    }

    public async Task SetRequestedThemeAsync()
    {
        if (App.MainWindow.Content is FrameworkElement rootElement)
        {
            rootElement.RequestedTheme = Theme;
            if (App.MainWindow.SystemBackdrop == null)
            {
                ApplyMainBackdrop(MainBackdropIndex);
            }

            TitleBarHelper.UpdateTitleBar(Theme);
        }

        ThemeChanged?.Invoke(this, Theme);

        await Task.CompletedTask;
    }

    private async Task<ElementTheme> LoadThemeFromSettingsAsync()
    {
        var themeName = await _localSettingsService.ReadSettingAsync<string>(SettingsKey);

        if (Enum.TryParse(themeName, out ElementTheme cacheTheme))
        {
            return cacheTheme;
        }

        return ElementTheme.Default;
    }

    private async Task SaveThemeInSettingsAsync(ElementTheme theme)
    {
        await _localSettingsService.SaveSettingAsync(SettingsKey, theme.ToString());
    }
}
