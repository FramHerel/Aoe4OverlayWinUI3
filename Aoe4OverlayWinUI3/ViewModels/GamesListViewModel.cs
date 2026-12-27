using System.Collections.ObjectModel;

using Aoe4OverlayWinUI3.Contracts.Services;
using Aoe4OverlayWinUI3.Contracts.ViewModels;
using Aoe4OverlayWinUI3.Core.Contracts.Services;
using Aoe4OverlayWinUI3.Core.Models;
using Aoe4OverlayWinUI3.Messages;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml;

namespace Aoe4OverlayWinUI3.ViewModels;

public partial class GamesListViewModel : ObservableRecipient, INavigationAware
{
    private readonly IAoe4ApiService _aoe4ApiService;

    private readonly ILocalSettingsService _localSettingsService;

    // 自动刷新定时器：每 1 分钟触发一次刷新检查
    private readonly DispatcherTimer _autoRefreshTimer;
    // 上次成功刷新的 UTC 时间戳，用于 10 秒最低间隔限速
    // static：跨页面实例共享，避免每次切页创建新 ViewModel 时重置
    private static DateTime _lastRefreshTime = DateTime.MinValue;
    // 缓存最近一次 API 返回的对局数据，切页回来看缓存，不空跑 API
    private static List<GameMatch>? _cachedMatches;
    private static string? _cachedProfileId;
    private static int _bindingVersion;
    private CancellationTokenSource? _activeLoad;
    private string? _displayedProfileId;
    private List<GameMatch>? _displayedMatches;
    // 最小刷新间隔：10 秒内不允许发起第二次请求
    private static readonly TimeSpan MinRefreshInterval = TimeSpan.FromSeconds(10);
    // 自动刷新间隔：每 60 秒触发一次定时器 tick
    private static readonly TimeSpan AutoRefreshInterval = TimeSpan.FromMinutes(1);

    public ObservableCollection<GameItemViewModel> Games { get; } = [];

    [ObservableProperty]
    public partial bool IsLoading
    {
        get; set;
    }

    // 是否已绑定账户（存在保存的 ProfileId）
    [ObservableProperty]
    public partial bool HasSavedProfile
    {
        get; set;
    }

    // 最近一次请求是否失败（用于显示错误提示与重试入口）
    [ObservableProperty]
    public partial bool HasLoadError
    {
        get; set;
    }

    // 缓存跨页面实例共享，只注册一次，避免强引用临时页面实例。
    static GamesListViewModel()
    {
        StrongReferenceMessenger.Default.Register<PlayerChangedMessage>(typeof(GamesListViewModel), static (_, message) =>
        {
            if (message.Value == null || message.Value.ProfileId.ToString() != _cachedProfileId)
            {
                _bindingVersion++;
                _cachedProfileId = null;
                _cachedMatches = null;
                _lastRefreshTime = DateTime.MinValue;
            }
        });
    }

    public GamesListViewModel(IAoe4ApiService aoe4ApiService, ILocalSettingsService localSettingsService)
    {
        _aoe4ApiService = aoe4ApiService;
        _localSettingsService = localSettingsService;

        _autoRefreshTimer = new DispatcherTimer();
        // 定时器 tick 回调
        _autoRefreshTimer.Tick += OnAutoRefreshTick;
        // 设置自动刷新间隔（OnNavigatedTo 中 Start，OnNavigatedFrom 中 Stop）
        _autoRefreshTimer.Interval = AutoRefreshInterval;
    }

    public async void OnNavigatedTo(object parameter)
    {
        // 进入页面时启动自动刷新定时器
        _autoRefreshTimer.Start();
        await LoadDataAsync(useCache: true);
    }

    public void OnNavigatedFrom()
    {
        // 离开页面时停止自动刷新定时器，避免后台浪费资源
        _autoRefreshTimer.Stop();
        _activeLoad?.Cancel();
    }

    [RelayCommand]
    private async Task Refresh()
    {
        // 受 10 秒最低间隔限制，点击太频繁不会发起请求
        if (!CanRefresh())
        {
            return;
        }

        // 先更新时间戳再请求，确保 10 秒窗口有效
        _lastRefreshTime = DateTime.UtcNow;
        await LoadDataAsync();
    }

    // 错误提示中的重试入口：不受 10 秒限速影响，但避免与进行中的请求重叠
    [RelayCommand]
    private async Task Retry()
    {
        if (IsLoading)
        {
            return;
        }

        _lastRefreshTime = DateTime.UtcNow;
        await LoadDataAsync();
    }

    // 定时器回调：每 1 分钟触发一次，受相同 10 秒限速约束
    private void OnAutoRefreshTick(object? sender, object e)
    {
        if (!CanRefresh())
        {
            return;
        }

        _lastRefreshTime = DateTime.UtcNow;
        // 定时器回调中 fire-and-forget 执行数据加载
        _ = LoadDataAsync();
    }

    // 检查距离上次刷新是否已超过 10 秒最小间隔
    private bool CanRefresh()
    {
        return (DateTime.UtcNow - _lastRefreshTime) >= MinRefreshInterval;
    }

    public async Task LoadDataAsync(bool useCache = false)
    {
        if (_activeLoad is { IsCancellationRequested: false })
        {
            return;
        }

        using var load = new CancellationTokenSource();
        _activeLoad = load;
        var version = _bindingVersion;
        try
        {
            await LoadGamesAsync(useCache, load.Token);
        }
        catch (Exception) when (load.IsCancellationRequested)
        {
            // 离开页面时主动取消，不显示加载错误。
        }
        catch (Exception)
        {
            if (version == _bindingVersion && _cachedProfileId == _displayedProfileId)
            {
                HasLoadError = true;
            }
        }
        finally
        {
            if (_activeLoad == load)
            {
                _activeLoad = null;
                IsLoading = false;
            }
        }
    }

    private async Task LoadGamesAsync(bool useCache, CancellationToken ct)
    {
        // 离页期间切换或解除绑定时，在异步读取设置前清掉缓存页面的旧记录。
        if (_displayedMatches != null && _cachedMatches == null)
        {
            Games.Clear();
            _displayedMatches = null;
        }

        // 从本地设置中读取保存的 profileId
        var version = _bindingVersion;
        var profileId = await _localSettingsService.ReadSettingAsync<string>("SavedProfileId");
        if (ct.IsCancellationRequested || version != _bindingVersion)
        {
            return;
        }
        if (_cachedProfileId != profileId)
        {
            // 跨页面共享的缓存和刷新间隔只对同一玩家有效。
            _cachedProfileId = profileId;
            _cachedMatches = null;
            _lastRefreshTime = DateTime.MinValue;
        }

        if (_displayedProfileId != profileId)
        {
            _displayedProfileId = profileId;
            _displayedMatches = null;
            if (Games.Count > 0)
            {
                Games.Clear();
            }
            HasLoadError = false;
        }

        HasSavedProfile = !string.IsNullOrEmpty(profileId);
        // 如果没有绑定帐户，显示空状态提示，不进入加载流程
        if (string.IsNullOrEmpty(profileId))
        {
            // 未绑定账户时无内容可加载，清除上一次残留的错误提示
            HasLoadError = false;
            return;
        }

        var matches = _cachedMatches;
        if (!useCache || matches == null || CanRefresh())
        {
            IsLoading = true;
            matches = await _aoe4ApiService.GetMatchHistoryAsync(profileId, 50, ct);
            if (ct.IsCancellationRequested || version != _bindingVersion || _cachedProfileId != profileId)
            {
                return;
            }

            _cachedMatches = matches;
            _lastRefreshTime = DateTime.UtcNow;
        }
        else if (ReferenceEquals(matches, _displayedMatches))
        {
            // 同一页已展示这批缓存，保留现有行和滚动位置。
            return;
        }

        HasLoadError = false;
        Games.Clear();
        foreach (var match in matches)
        {
            Games.Add(new GameItemViewModel(match, profileId));
        }
        _displayedMatches = matches;
    }
}
