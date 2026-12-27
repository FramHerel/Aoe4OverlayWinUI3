using Aoe4OverlayWinUI3.Contracts.Services;
using Aoe4OverlayWinUI3.Core.Contracts.Services;
using Aoe4OverlayWinUI3.Core.Models;
using Aoe4OverlayWinUI3.Helpers;
using Aoe4OverlayWinUI3.Messages;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Dispatching;

namespace Aoe4OverlayWinUI3.ViewModels;

public partial class OverlayViewModel : ObservableRecipient, IDisposable
{
    private readonly IAoe4ApiService _aoe4ApiService;
    private readonly ILocalSettingsService _localSettingsService;

    private CancellationTokenSource? _activeRefresh;

    private DispatcherQueueTimer? _refreshTimer;
    private string? _targetProfileId;
    private bool _receivedPlayerChange;
    private DateTime _lastUpdated;

    // Dispose 可能被不同的关闭路径重复调用，此标记用于保证清理逻辑只执行一次。
    private bool _isDisposed;

    // 加载情况
    [ObservableProperty]
    public partial bool IsLoading
    {
        get;
        set;
    }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    public bool HasMatch => CurrentMatch != null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMatch))]
    public partial LastMatch? CurrentMatch
    {
        get;
        set;
    }

    public OverlayViewModel(IAoe4ApiService aoe4ApiService, ILocalSettingsService localSettingsService)
    {
        _aoe4ApiService = aoe4ApiService;
        _localSettingsService = localSettingsService;

        // 定时器
        SetupTimer();

        // 热切换
        StrongReferenceMessenger.Default.Register<PlayerChangedMessage>(this, (r, m) =>
        {
            // 消息可能与窗口关闭发生在相邻的 UI 消息循环中。
            // 已释放的实例不再响应玩家切换，也不能重新启动刷新定时器。
            if (_isDisposed)
            {
                return;
            }

            _receivedPlayerChange = true;
            if (m.Value == null)
            {
                _targetProfileId = null;
                _refreshTimer?.Stop();
                _activeRefresh?.Cancel();
                IsLoading = false;
                CurrentMatch = null;
                StatusMessage = "Overlay_Unbound".GetLocalized();
                return;
            }

            var profileId = m.Value.ProfileId.ToString();
            if (_targetProfileId != profileId)
            {
                _targetProfileId = profileId;
                CurrentMatch = null;
                StatusMessage = string.Empty;
            }

            _ = RefreshDataAsync();
            _refreshTimer?.Start();
        });

        _ = InitializeOverlayAsync();
    }

    private async Task InitializeOverlayAsync()
    {
        var profileId = await _localSettingsService.ReadSettingAsync<string>("SavedProfileId");

        // 读取期间可能已经收到玩家切换消息，优先使用消息中的玩家。
        if (_isDisposed || _receivedPlayerChange)
        {
            return;
        }

        if (!string.IsNullOrEmpty(profileId))
        {
            _targetProfileId = profileId;
            _refreshTimer?.Start();
            await RefreshDataAsync();
        }
        else
        {
            StatusMessage = "Overlay_Unbound".GetLocalized();
        }
    }

    private void SetupTimer()
    {
        _refreshTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _refreshTimer.Interval = TimeSpan.FromSeconds(30); // 30秒一次

        // 使用具名处理方法代替匿名 lambda，以便 Dispose 时能够准确解除事件订阅。
        _refreshTimer.Tick += OnRefreshTimerTick;
    }

    // async void 仅用于 DispatcherQueueTimer 的事件处理入口；
    // 实际异步刷新逻辑仍封装在返回 Task 的 RefreshDataAsync 中。
    private async void OnRefreshTimerTick(DispatcherQueueTimer sender, object args)
    {
        if (_activeRefresh == null)
        {
            await RefreshDataAsync();
        }
    }

    private async Task RefreshDataAsync()
    {
        var profileId = _targetProfileId;
        if (_isDisposed || string.IsNullOrEmpty(profileId))
        {
            return;
        }

        // 先接管刷新状态，再取消旧请求，避免旧请求同步结束时关闭新请求的加载提示。
        using var refresh = new CancellationTokenSource();
        var previous = _activeRefresh;
        _activeRefresh = refresh;
        previous?.Cancel();
        // 后台刷新保留原来的对局或提示，不让加载动画遮挡玩家数据。
        IsLoading = !HasMatch && string.IsNullOrEmpty(StatusMessage);
        try
        {
            var match = await _aoe4ApiService.GetLastMatchAsync(profileId, refresh.Token);
            if (refresh.IsCancellationRequested)
            {
                return;
            }

            CurrentMatch = match;
            if (long.TryParse(profileId, out var id) &&
                match?.Teams?.SelectMany(team => team).FirstOrDefault(p => p.ProfileId == id) is { } player)
            {
                StrongReferenceMessenger.Default.Send(new ProfileUpdatedMessage(player));
            }
            _lastUpdated = DateTime.Now;
            StatusMessage = match == null ? "Overlay_NoMatch".GetLocalized() : string.Empty;
        }
        catch (Exception) when (refresh.IsCancellationRequested)
        {
            // 切换玩家、解绑或关闭窗口后，忽略旧请求的错误。
        }
        catch (Exception)
        {
            StatusMessage = HasMatch
                ? string.Format("Overlay_Stale".GetLocalized(), _lastUpdated)
                : "Overlay_LoadFailed".GetLocalized();
        }
        finally
        {
            if (_activeRefresh == refresh)
            {
                _activeRefresh = null;
                IsLoading = false;
            }
        }
    }

    public void Dispose()
    {
        // 保证 Dispose 幂等，避免重复取消令牌或重复释放资源。
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        // 首先取消异步操作，阻止初始化和刷新流程在窗口关闭后继续工作。
        _activeRefresh?.Cancel();

        // StrongReferenceMessenger 会强引用接收者，必须显式注销，
        // 否则每次重新打开覆盖层创建的旧 ViewModel 都无法被垃圾回收。
        StrongReferenceMessenger.Default.Unregister<PlayerChangedMessage>(this);

        if (_refreshTimer != null)
        {
            // 停止周期刷新并解除事件订阅，切断 DispatcherQueue 对旧实例的引用链。
            _refreshTimer.Stop();
            _refreshTimer.Tick -= OnRefreshTimerTick;
            _refreshTimer = null;
        }

        GC.SuppressFinalize(this);
    }

}
