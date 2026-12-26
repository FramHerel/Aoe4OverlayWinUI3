using Aoe4OverlayWinUI3.ViewModels;

using Aoe4OverlayWinUI3.Helpers;
using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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

    public static string GetRankName(bool isTeam, string tier, string division) =>
        $"{GetModeName(isTeam)} · {("Profile_Rank_" + tier).GetLocalized()} {division}".TrimEnd();

    public static bool CanCopy(string? id) => !string.IsNullOrWhiteSpace(id);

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
