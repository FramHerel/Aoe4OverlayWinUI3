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
    private int _bindingVersion;

    // 加载情况
    [ObservableProperty]
    public partial bool IsLoading
    {
        get;
        set;
    }

    // 玩家数据
    [ObservableProperty]
    public partial Player? Player
    {
        get;
        set;
    }

    // 是否已绑定账户（存在保存的 ProfileId）
    // 驱动资料页的空状态显示：未绑定时显示"尚未绑定账户"提示
    [ObservableProperty]
    public partial bool HasSavedProfile
    {
        get;
        set;
    }

    // 构造函数
    public ProfileViewModel(IAoe4ApiService aoe4ApiService, ILocalSettingsService localSettingsService)
    {
        _aoe4ApiService = aoe4ApiService;
        _localSettingsService = localSettingsService;

        // 注册消息接收器，监听 PlayerChangedMessage
        StrongReferenceMessenger.Default.Register<PlayerChangedMessage>(this, (r, m) =>
        {
            _bindingVersion++;
            IsLoading = false;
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

        var version = _bindingVersion;
        var savedId = await _localSettingsService.ReadSettingAsync<string>("SavedProfileId");
        if (version != _bindingVersion)
        {
            return;
        }
        // 同步空状态：有保存的 ID 才认为已绑定账户
        HasSavedProfile = !string.IsNullOrWhiteSpace(savedId);
        if (!string.IsNullOrWhiteSpace(savedId))
        {
            await FetchDataAsync(savedId, version);
        }
    }

    // 从 API 获取数据的方法
    private async Task FetchDataAsync(string id, int version)
    {
        IsLoading = true;
        try
        {
            var player = await _aoe4ApiService.GetPlayerAsync(id);
            if (version == _bindingVersion)
            {
                Player = player;
            }
        }
        finally
        {
            if (version == _bindingVersion)
            {
                IsLoading = false;
            }
        }
    }
}
