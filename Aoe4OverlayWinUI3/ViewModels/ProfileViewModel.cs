using Aoe4OverlayWinUI3.Contracts.Services;
using Aoe4OverlayWinUI3.Core.Contracts.Services;
using Aoe4OverlayWinUI3.Core.Models;
using Aoe4OverlayWinUI3.Messages;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;

namespace Aoe4OverlayWinUI3.ViewModels;

public partial class ProfileViewModel : ObservableRecipient
{
    // 依赖的服务
    private readonly IAoe4ApiService _aoe4ApiService;
    private readonly ILocalSettingsService _localSettingsService;
    private CancellationTokenSource? _activeLoad;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNoAccount))]
    public partial bool HasLoadError { get; set; }

    // 加载情况
    [ObservableProperty]
    public partial bool IsLoading
    {
        get;
        set;
    }

    // 玩家数据
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProfileIdText))]
    [NotifyPropertyChangedFor(nameof(SteamIdText))]
    public partial Player? Player
    {
        get;
        set;
    }

    public string ProfileIdText => Player is { ProfileId: > 0 } player
        ? player.ProfileId.ToString(System.Globalization.CultureInfo.InvariantCulture)
        : string.Empty;

    public string SteamIdText => Player?.SteamId?.Trim() ?? string.Empty;

    // 是否已绑定账户（存在保存的 ProfileId）
    // 驱动资料页的空状态显示：未绑定时显示"尚未绑定账户"提示
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNoAccount))]
    public partial bool HasSavedProfile
    {
        get;
        set;
    }

    public bool ShowNoAccount => !HasSavedProfile && !HasLoadError;

    // 构造函数
    public ProfileViewModel(IAoe4ApiService aoe4ApiService, ILocalSettingsService localSettingsService)
    {
        _aoe4ApiService = aoe4ApiService;
        _localSettingsService = localSettingsService;

        // 注册消息接收器，监听 PlayerChangedMessage
        StrongReferenceMessenger.Default.Register<PlayerChangedMessage>(this, (r, m) =>
        {
            CancelLoad();
            HasLoadError = false;
            Player = m.Value;
            // 同步空状态：收到非空玩家消息说明刚绑定成功，视为已绑定账户
            HasSavedProfile = m.Value != null;
        });
    }

    // 加载数据的方法
    public async Task OnNavigatedTo()
    {
        // 如果已经有数据了，就不重复加载
        if (Player != null) return;

        CancelLoad();
        using var load = new CancellationTokenSource();
        _activeLoad = load;
        HasLoadError = false;
        try
        {
            var savedId = await _localSettingsService.ReadSettingAsync<string>("SavedProfileId");
            load.Token.ThrowIfCancellationRequested();
            HasSavedProfile = !string.IsNullOrWhiteSpace(savedId);
            if (string.IsNullOrWhiteSpace(savedId))
            {
                return;
            }

            IsLoading = true;
            var player = await _aoe4ApiService.GetPlayerAsync(savedId, load.Token);
            load.Token.ThrowIfCancellationRequested();
            Player = player;
            HasLoadError = player == null;
        }
        catch (Exception) when (load.IsCancellationRequested)
        {
            // 切页或切换玩家后忽略旧请求。
        }
        catch (Exception)
        {
            HasLoadError = true;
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

    public void CancelLoad()
    {
        _activeLoad?.Cancel();
        IsLoading = false;
    }
}
