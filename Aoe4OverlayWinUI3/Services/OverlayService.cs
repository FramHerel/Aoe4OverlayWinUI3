using System.Diagnostics;
using Aoe4OverlayWinUI3.Contracts.Services;
using Aoe4OverlayWinUI3.Core.Models;
using Aoe4OverlayWinUI3.Messages;
using Aoe4OverlayWinUI3.Models;
using Aoe4OverlayWinUI3.Views;
using CommunityToolkit.Mvvm.Messaging;
using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using NHotkey;
using NHotkey.WinUI;
using Windows.System;

namespace Aoe4OverlayWinUI3.Services;

public class OverlayService : IOverlayService
{
    private const int GwlExStyle = -20;
    private const long WsExLayered = 0x00080000L;
    private const long WsExNoActivate = 0x08000000L;
    private const long WsExTransparent = 0x00000020L;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpFrameChanged = 0x0020;

    private readonly IServiceProvider _serviceProvider;
    private readonly SemaphoreSlim _saveLock = new(1, 1);
    private OverlayWindow? _overlayWindow;

    // 退出流程可能被重复触发，用该标记保证资源只释放一次
    private bool _isShutDown;

    private System.Timers.Timer? _saveConfigTimer;

    public string CurrentHotkeyText { get; private set; } = "Ctrl + F12";

    // 最后一次注册成功的热键，注册失败时用于恢复
    private VirtualKey _lastRegisteredKey = VirtualKey.F12;
    private VirtualKeyModifiers _lastRegisteredModifiers = VirtualKeyModifiers.Control;

    public int CurrentBackdropIndex { get; private set; }
    public OverlayColors Colors { get; private set; } = new();

    private readonly ILocalSettingsService _localSettingsService;

    // 切换覆盖层显示状态的方法
    public OverlayService(ILocalSettingsService localSettingsService, IServiceProvider serviceProvider)
    {
        _localSettingsService = localSettingsService;
        _serviceProvider = serviceProvider;
    }

    public async Task InitializeAsync()
    {
        try
        {
            Debug.WriteLine("[OverlayService] Initializing...");
            // 读取保存的键位，如果没有则使用默认 Ctrl + F12
            var savedKey = (VirtualKey)(await _localSettingsService.ReadSettingAsync<int?>("Hotkey_Key") ?? (int)VirtualKey.F12);
            var savedModifiers = (VirtualKeyModifiers)(await _localSettingsService.ReadSettingAsync<int?>("Hotkey_Modifiers") ?? (int)VirtualKey.Control);
            CurrentHotkeyText = GetHotkeyDisplay(savedKey, savedModifiers);

            CurrentBackdropIndex = await _localSettingsService.ReadSettingAsync<int?>("OverlayBackdropIndex") ?? 0;

            Debug.WriteLine($"[OverlayService] Registering initial hotkey: {CurrentHotkeyText}");
            if (RegisterHotkey("ToggleOverlay", savedKey, savedModifiers))
            {
                _lastRegisteredKey = savedKey;
                _lastRegisteredModifiers = savedModifiers;
            }
            else
            {
                Debug.WriteLine($"[OverlayService] Saved hotkey is unavailable: {CurrentHotkeyText}");
            }
            Debug.WriteLine("[OverlayService] Initialization complete.");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to initialize OverlayService: {ex}");
        }

        try
        {
            Colors = await _localSettingsService.ReadSettingAsync<OverlayColors>("OverlayColors") ?? new();
        }
        catch (Exception)
        {
            Debug.WriteLine("Unable to load overlay colors. Using defaults.");
        }
    }

    // 切换覆盖层显示状态的方法
    public async Task ToggleOverlay(bool enable)
    {
        if (enable)
        {
            if (_overlayWindow != null)
            {
                return;
            }

            // 实例
            _overlayWindow = _serviceProvider.GetRequiredService<OverlayWindow>();

            // 固定属性
            _overlayWindow.SetIsAlwaysOnTop(true);
            _overlayWindow.AppWindow.IsShownInSwitchers = false;
            _overlayWindow.SetIsMaximizable(false);
            _overlayWindow.SetIsMinimizable(false);

            // 监听窗口位置和大小变化事件，触发保存
            _overlayWindow.AppWindow.Changed += OnAppWindowChanged;

            // 监听窗口关闭事件，清理引用并同步状态
            _overlayWindow.Closed += OnOverlayWindowClosed;

            // 恢复位置
            await RestoreWindowRectAsync();

            SetOverlayEditMode(false);

            // 应用当前背板风格
            ApplyBackdrop();
            _overlayWindow.ApplyTextColors(Colors);

            // --- 显示窗口 ---
            _overlayWindow.Show();
            SetOverlayEditMode(false);
        }
        else
        {
            // 隐藏窗口
            _overlayWindow?.Close();
        }
    }
    private void OnOverlayWindowClosed(object sender, WindowEventArgs args)
    {
        // 清理引用
        if (_overlayWindow != null)
        {
            _overlayWindow.AppWindow.Changed -= OnAppWindowChanged;
            _overlayWindow.Closed -= OnOverlayWindowClosed;
            _overlayWindow = null;
        }

        // 同步 UI 状态
        WeakReferenceMessenger.Default.Send(new OverlayStatusChangedMessage(false));
        Debug.WriteLine("[OverlayService] Window closed by user, status synced.");
    }
    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (args.DidPositionChange || args.DidSizeChange)
        {
            RestartSaveTimer(sender);
        }
    }

    // 更新背板风格的方法
    public void UpdateBackdrop(int value)
    {
        CurrentBackdropIndex = value;
        _ = _localSettingsService.SaveSettingAsync("OverlayBackdropIndex", value);
        ApplyBackdrop();
    }

    public void PreviewColors(OverlayColors colors)
    {
        if (_overlayWindow == null)
        {
            return;
        }

        if (_overlayWindow.SystemBackdrop is TransparentTintBackdrop backdrop && backdrop.TintColor != colors.Background)
        {
            backdrop.TintColor = colors.Background;
        }
        _overlayWindow.ApplyTextColors(colors);
    }

    public async Task UpdateColorsAsync(OverlayColors colors)
    {
        await _localSettingsService.SaveSettingAsync("OverlayColors", colors);
        Colors = colors;
        PreviewColors(colors);
    }

    private void ApplyBackdrop()
    {
        if (_overlayWindow == null)
        {
            return;
        }

        _overlayWindow.SystemBackdrop = CurrentBackdropIndex switch
        {
            0 => new TransparentTintBackdrop { TintColor = Colors.Background },
            1 => new MicaBackdrop(),
            2 => new DesktopAcrylicBackdrop(),
            _ => null
        };

    }

    // 设置 Overlay 的 EditMode
    public void SetOverlayEditMode(bool isEditing)
    {
        if (_overlayWindow == null)
        {
            return;
        }

        _overlayWindow.ShowEditModeBorder(isEditing);
        if (isEditing)
        {
            // 切换鼠标穿透状态
            SetIsClickThrough(false);
            if (_overlayWindow.AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.IsResizable = true;
            }
        }
        else
        {
            // 恢复鼠标穿透状态
            if (_overlayWindow.AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.IsResizable = false;
            }
            SetIsClickThrough(true);
        }
    }

    // 添加鼠标点击可穿越功能
    public void SetIsClickThrough(bool isClickThrough)
    {
        if (_overlayWindow == null)
        {
            return;
        }

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(_overlayWindow);
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var exStyle = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        var clickThroughStyles = WsExLayered | WsExTransparent | WsExNoActivate;
        var updatedExStyle = isClickThrough
            ? exStyle | clickThroughStyles
            : exStyle & ~clickThroughStyles;

        if (updatedExStyle == exStyle)
        {
            return;
        }

        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(updatedExStyle));
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
    }

    // 注册快捷键，返回是否注册成功
    public bool RegisterHotkey(string name, VirtualKey key, VirtualKeyModifiers modifiers)
    {
        try
        {
            Debug.WriteLine($"[OverlayService] RegisterHotkey: {name}, {key}, {modifiers}");
            HotkeyManager.Current.AddOrReplace(name, key, modifiers, OnHotkeyInvoked);
            Debug.WriteLine($"[OverlayService] Hotkey registered successfully: {name}");
            return true;
        }
        catch (NHotkey.HotkeyAlreadyRegisteredException)
        {
            Debug.WriteLine($"Hotkey {key} + {modifiers} is already registered by another window!");
            return false;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Hotkey binding failed: {ex.Message}");
            return false;
        }
    }

    // 注销快捷键
    public void UnregisterHotkey(string name)
    {
        HotkeyManager.Current.Remove(name);
    }

    private async void OnHotkeyInvoked(object? sender, HotkeyEventArgs e)
    {
        try
        {
            bool newStatus = !(_overlayWindow?.Visible ?? false);
            await ToggleOverlay(newStatus);
            WeakReferenceMessenger.Default.Send(new OverlayStatusChangedMessage(newStatus));
            e.Handled = true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Hotkey handler error: {ex}");
        }
    }

    // 释放资源的方法
    public void ShutDown()
    {
        // 保证只执行一次，重复调用直接返回
        if (_isShutDown)
        {
            return;
        }

        _isShutDown = true;

        // 注销所有热键，防止内存泄漏或系统钩子残留
        try
        {
            UnregisterHotkey("ToggleOverlay");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[OverlayService] Failed to unregister hotkey: {ex.Message}");
        }

        if (_overlayWindow != null)
        {
            try
            {
                _overlayWindow.AppWindow.Changed -= OnAppWindowChanged; // 注销事件
                _overlayWindow.Close(); // Close 会触发释放逻辑
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[OverlayService] Failed to close overlay window: {ex.Message}");
            }

            _overlayWindow = null;
        }

        // 停止并释放保存计时器，避免它在窗口销毁后继续触发保存
        try
        {
            _saveConfigTimer?.Stop();
            _saveConfigTimer?.Dispose();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[OverlayService] Failed to dispose save timer: {ex.Message}");
        }

        _saveConfigTimer = null;
    }

    // 恢复窗口的方法
    private async Task RestoreWindowRectAsync()
    {
        if (_overlayWindow == null)
        {
            return;
        }

        var savedRect = await _localSettingsService.ReadSettingAsync<OverlayRect?>("OverlayWindowRect");
        bool restored = false;

        if (savedRect.HasValue)
        {
            var rect = savedRect.Value;

            var displayArea = Microsoft.UI.Windowing.DisplayArea.GetFromRect(new Windows.Graphics.RectInt32(rect.X, rect.Y, rect.Width, rect.Height), Microsoft.UI.Windowing.DisplayAreaFallback.None);

            if (displayArea != null)
            {
                _overlayWindow.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(rect.X, rect.Y, rect.Width, rect.Height));
                restored = true;
            }

        }
        if (!restored)
        {
            // 没有保存过位置，默认居中并设置初始大小
            _overlayWindow.Width = 650;
            _overlayWindow.Height = 178;
            _overlayWindow.CenterOnScreen();
        }
    }

    //  重启保存窗口位置的计时器
    private void RestartSaveTimer(AppWindow appWindow)
    {
        // 停止并销毁旧计时器
        _saveConfigTimer?.Stop();
        _saveConfigTimer?.Dispose();

        // 500ms 后触发执行保存
        _saveConfigTimer = new System.Timers.Timer(500)
        {
            AutoReset = false
        };
        // 事件触发时保存窗口
        _saveConfigTimer.Elapsed += async (s, e) =>
        {
            await SaveOverlayRectAsync(appWindow);
        };
        // 启动计时器
        _saveConfigTimer.Start();
    }

    private async Task SaveOverlayRectAsync(AppWindow appWindow)
    {
        await _saveLock.WaitAsync();
        try
        {
            var rect = new OverlayRect
            {
                X = appWindow.Position.X,
                Y = appWindow.Position.Y,
                Width = appWindow.Size.Width,
                Height = appWindow.Size.Height
            };
            await _localSettingsService.SaveSettingAsync("OverlayWindowRect", rect);
            Debug.WriteLine($"[Overlay] Configuration saved: {rect.X}, {rect.Y}, {rect.Width}x{rect.Height}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Overlay] Failed to save rect: {ex.Message}");
        }
        finally
        {
            _saveLock.Release();
        }

    }

    // 更新快捷键的方法：先注册成功，再保存配置
    public bool UpdateHotkey(VirtualKey key, VirtualKeyModifiers modifiers)
    {
        if (!RegisterHotkey("ToggleOverlay", key, modifiers))
        {
            // 注册失败：不保存、不更新显示，恢复上一个可用热键
            var restored = RegisterHotkey("ToggleOverlay", _lastRegisteredKey, _lastRegisteredModifiers);
            Debug.WriteLine($"[OverlayService] UpdateHotkey failed, restore previous hotkey ({_lastRegisteredKey}, {_lastRegisteredModifiers}): {restored}");
            return false;
        }

        _lastRegisteredKey = key;
        _lastRegisteredModifiers = modifiers;
        CurrentHotkeyText = GetHotkeyDisplay(key, modifiers);
        _ = _localSettingsService.SaveSettingAsync("Hotkey_Key", (int)key);
        _ = _localSettingsService.SaveSettingAsync("Hotkey_Modifiers", (int)modifiers);
        return true;
    }

    //  获取快捷键显示文本的方法
    public string GetHotkeyDisplay(VirtualKey key, VirtualKeyModifiers modifiers)
    {
        var parts = new List<string>();

        // 修饰键
        if (modifiers.HasFlag(VirtualKeyModifiers.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(VirtualKeyModifiers.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(VirtualKeyModifiers.Menu)) parts.Add("Alt");
        if (modifiers.HasFlag(VirtualKeyModifiers.Windows)) parts.Add("Win");

        // 主键（如果是 None 则跳过）
        if (key != VirtualKey.None)
        {
            parts.Add(key.ToString());
        }

        return parts.Count > 0 ? string.Join(" + ", parts) : " ";
    }

    // 获取保存的快捷键文本的方法
    public async Task<string> GetSavedHotkeyTextAsync()
    {
        var savedKey = await _localSettingsService.ReadSettingAsync<int?>("Hotkey_Key")
                       ?? (int)VirtualKey.F12;

        var savedMod = await _localSettingsService.ReadSettingAsync<int?>("Hotkey_Modifiers")
                       ?? (int)VirtualKey.Control;

        return GetHotkeyDisplay((VirtualKey)savedKey, (VirtualKeyModifiers)savedMod);
    }

    //  取消快捷键更新，恢复到保存的状态
    public async Task CancelHotkeyUpdate()
    {
        await InitializeAsync();
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
}
