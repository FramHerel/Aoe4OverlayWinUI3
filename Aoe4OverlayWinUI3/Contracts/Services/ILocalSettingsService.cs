namespace Aoe4OverlayWinUI3.Contracts.Services;

public interface ILocalSettingsService
{
    Task<T?> ReadSettingAsync<T>(string key);

    Task SaveSettingAsync<T>(string key, T value);

    Task RemoveSettingAsync(string key);
}
