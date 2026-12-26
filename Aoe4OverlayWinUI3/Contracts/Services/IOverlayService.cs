using Windows.System;

using Aoe4OverlayWinUI3.Models;

namespace Aoe4OverlayWinUI3.Contracts.Services;

public interface IOverlayService
{
    string CurrentHotkeyText
    {
        get;
    }

    Task InitializeAsync();
    void SetOverlayEditMode(bool isEditing);
    Task ToggleOverlay(bool enable);
    void UpdateBackdrop(int value);
    int CurrentBackdropIndex { get; }
    OverlayColors Colors { get; }
    void PreviewColors(OverlayColors colors);
    Task UpdateColorsAsync(OverlayColors colors);
    bool RegisterHotkey(string name, VirtualKey key, VirtualKeyModifiers modifiers);
    void UnregisterHotkey(string name);
    void ShutDown();
    bool UpdateHotkey(VirtualKey key, VirtualKeyModifiers modifiers);
    string GetHotkeyDisplay(VirtualKey key, VirtualKeyModifiers modifiers);
    Task<string> GetSavedHotkeyTextAsync();
    Task CancelHotkeyUpdate();
}
