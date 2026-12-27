using Aoe4OverlayWinUI3.Contracts.Services;
using Aoe4OverlayWinUI3.Core.Models;
using Aoe4OverlayWinUI3.Messages;
using Aoe4OverlayWinUI3.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Aoe4OverlayWinUI3.ViewModels;

public partial class ProfileViewModel : ObservableRecipient
{
    // 依赖的服务
    private readonly ILocalSettingsService _localSettingsService;
    private readonly PlayerProfileCache _profileCache;
    private CancellationTokenSource? _activeLoad;
    private BitmapImage? _avatar;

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
    [NotifyPropertyChangedFor(nameof(HasSteamId))]
    [NotifyPropertyChangedFor(nameof(Avatar))]
    public partial Player? Player
    {
        get;
        set;
    }

    public BitmapImage? Avatar => _avatar;

    partial void OnPlayerChanged(Player? oldValue, Player? newValue)
    {
        if (oldValue?.ProfileId != newValue?.ProfileId || _avatar?.UriSource != newValue?.AvatarUri)
        {
            ClearAvatar();
            if (newValue?.AvatarUri is { } uri)
            {
                _avatar = new BitmapImage();
                _avatar.ImageFailed += OnAvatarFailed;
                _avatar.UriSource = uri;
            }
        }
    }

    private void OnAvatarFailed(object sender, object args)
    {
        // 不立即通知绑定重试，避免断网时反复请求。
        if (ReferenceEquals(sender, _avatar))
        {
            ClearAvatar();
        }
    }

    private void ClearAvatar()
    {
        if (_avatar != null)
        {
            _avatar.ImageFailed -= OnAvatarFailed;
            _avatar = null;
        }
    }

    public string ProfileIdText => Player is { ProfileId: > 0 } player
        ? player.ProfileId.ToString(System.Globalization.CultureInfo.InvariantCulture)
        : string.Empty;

    public string SteamIdText => Player?.SteamId?.Trim() ?? string.Empty;

    public bool HasSteamId => SteamIdText.Length > 0;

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
    public ProfileViewModel(ILocalSettingsService localSettingsService, PlayerProfileCache profileCache)
    {
        _profileCache = profileCache;
        _localSettingsService = localSettingsService;
        StrongReferenceMessenger.Default.Register<ProfileUpdatedMessage>(this, (_, m) => UpdateProfile(m.Value));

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

    private void UpdateProfile(LastMatchPlayer latest)
    {
        if (Player is not { } current || current.ProfileId != latest.ProfileId) return;

        var modes = current.Modes ?? current.Leaderboards;
        var oldSolo = modes?.GetValueOrDefault("rm_solo") ?? modes?.GetValueOrDefault("rm_1v1");
        var oldTeam = modes?.GetValueOrDefault("rm_team");
        var solo = MergeMode(oldSolo, latest.Modes?.GetValueOrDefault("rm_solo")
            ?? latest.Modes?.GetValueOrDefault("rm_1v1"));
        var team = MergeMode(oldTeam, latest.Modes?.GetValueOrDefault("rm_team"));
        var name = latest.Name ?? current.Name;
        var country = latest.Country ?? current.Country;
        var steamId = latest.SteamId ?? current.SteamId;
        var avatars = latest.Avatars ?? current.Avatars;
        if (name == current.Name && country == current.Country && steamId == current.SteamId &&
            avatars == current.Avatars && solo == oldSolo && team == oldTeam) return;

        Player = new Player
        {
            ProfileId = current.ProfileId,
            SiteUrl = current.SiteUrl,
            Name = name,
            Country = country,
            SteamId = steamId,
            Avatars = avatars,
            Modes = new() { ["rm_solo"] = solo, ["rm_team"] = team }
        };
        _ = _profileCache.SaveAsync(Player);
    }

    private static ProfileMode? MergeMode(ProfileMode? cached, ModeDetail? latest) =>
        latest?.RankLevel == null && latest?.Rating == null
            ? cached
            : new ProfileMode(latest?.RankLevel ?? cached?.RankLevel, latest?.Rating ?? cached?.Rating);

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
            IsLoading = true;
            var savedId = await _localSettingsService.ReadSettingAsync<string>("SavedProfileId");
            load.Token.ThrowIfCancellationRequested();
            HasSavedProfile = !string.IsNullOrWhiteSpace(savedId);
            if (string.IsNullOrWhiteSpace(savedId))
            {
                return;
            }

            if (!long.TryParse(savedId, out var id) || id <= 0)
            {
                HasLoadError = true;
                return;
            }

            var cached = await _profileCache.ReadAsync(id);
            load.Token.ThrowIfCancellationRequested();
            Player = cached ?? new Player
            {
                ProfileId = id,
                Name = $"ID {id}",
                SiteUrl = $"https://aoe4world.com/players/{id}"
            };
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
