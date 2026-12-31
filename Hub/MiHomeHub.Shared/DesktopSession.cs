// SPDX-License-Identifier: GPL-3.0-only
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using MiHomeHub.Services;
using MiHomeHub.Services.Windows;
using MiHomeHub.Views;
using SkiaSharp;

namespace MiHomeHub;

public sealed record DesktopInput(string Kind, double X = 0, double Y = 0, double Delta = 0,
    string? Value = null, bool Right = false, bool Ctrl = false, bool Shift = false, bool Alt = false,
    bool Repeat = false, int HoldMilliseconds = 0);

/// <summary>一个宿主进程只运行一份桌面窗口和轮询、定时、联动服务。
/// Skia 仅绘制本应用的 Avalonia 窗口，不读取宿主系统桌面。</summary>
public sealed class DesktopSession : IDisposable
{
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SemaphoreSlim _serial = new(1);
    private readonly CancellationTokenSource _stop = new();
    private readonly Thread _thread;
    private IClassicDesktopStyleApplicationLifetime _lifetime = null!;
    private Window? _pressed;
    private Window? _hovered;
    private bool _right;

    // 单一 UI 线程、单一指针。触屏先识别滚动或右键，再把已按住的时间交给桌面排序逻辑。
    internal static int DeferredPressMilliseconds { get; private set; }

    public Task<bool> HasActiveTimersAsync(CancellationToken ct = default) => OnUi(() =>
    {
        var vm = (ViewModels.MainViewModel)_lifetime.MainWindow!.DataContext!;
        return vm.IsLoggedIn && (vm.TimerItems.Any(t => t.Timer.Enabled) || vm.LinkageItems.Any(t => t.Timer.Enabled));
    }, ct);

    public Task Ready => _ready.Task;
    public bool Running => Ready.IsCompletedSuccessfully && _thread.IsAlive;

    public DesktopSession(string root, IProtection protection)
    {
        _thread = new Thread(() => Run(root, protection)) { Name = "MiHomeHub.UI", IsBackground = true };
        _thread.Start();
    }

    private void Run(string root, IProtection protection)
    {
        try
        {
            PortablePlatform.Initialize(root, protection);
            Program.BuildAvaloniaApp().SetupWithClassicDesktopLifetime([]);
            _lifetime = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
            var main = _lifetime.MainWindow!;
            main.Show();
            Dispatcher.UIThread.Post(() => _ready.TrySetResult(), DispatcherPriority.Loaded);
            Dispatcher.UIThread.MainLoop(_stop.Token);
            PrivacyLock.Shutdown();
            _lifetime.Shutdown();
        }
        catch (Exception ex)
        {
            if (!_ready.TrySetException(ex)) Console.Error.WriteLine(ex);
        }
    }

    // Avalonia.Headless 输入方法内部会泵送 UI 队列，防止多个请求在同一个输入回调内重入。
    private async Task<T> OnUi<T>(Func<T> action, CancellationToken ct, Func<T>? afterLayout = null)
    {
        await Ready.WaitAsync(ct).ConfigureAwait(false);
        await _serial.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!Running) throw new InvalidOperationException("界面已停止");
            var result = await Dispatcher.UIThread.InvokeAsync(action, DispatcherPriority.Normal, ct);
            if (afterLayout == null) return result;
            // 弹窗在 Loaded 阶段聚焦输入框，等它落位后再让宿主切换输入法。
            return await Dispatcher.UIThread.InvokeAsync(afterLayout, DispatcherPriority.Background, ct);
        }
        finally { _serial.Release(); }
    }

    private Window[] Windows()
    {
        var main = _lifetime.MainWindow!;
        // 显示隐私锁时绝不将主窗口绘制到锁屏后面。
        if (PrivacyLock.IsLocked)
        {
            if (!_lifetime.Windows.Any(w => w.IsVisible && w is Views.PrivacyLockWindow))
                PrivacyLock.ShowPrompt();
            return _lifetime.Windows.Where(w => w.IsVisible && w is Views.PrivacyLockWindow).ToArray();
        }
        return _lifetime.Windows.Where(w => w.IsVisible && w.WindowState != WindowState.Minimized)
            .OrderBy(w => w == main ? 0 : w is HotkeyToastWindow ? 2 : 1).ToArray();
    }

    private (int W, int H) SizeOf(Window[] windows) => (
        (int)Math.Ceiling(Math.Max(_lifetime.MainWindow!.ClientSize.Width, windows.Max(w => w.ClientSize.Width))),
        (int)Math.Ceiling(Math.Max(_lifetime.MainWindow.ClientSize.Height, windows.Max(w => w.ClientSize.Height))));

    private static Point Origin((int W, int H) area, Window window) =>
        window is HotkeyToastWindow ? window.Position.ToPoint(1) :
        new(Math.Floor((area.W - window.ClientSize.Width) / 2), Math.Floor((area.H - window.ClientSize.Height) / 2));

    private static Window? ActiveWindow(Window[] windows) =>
        windows.LastOrDefault(w => w is not HotkeyToastWindow);

    private static bool IsTyping(Window? window) => window is { IsKeyboardFocusWithin: true }
        && window.FocusManager?.GetFocusedElement() is TextBox;

    public Task<SKBitmap?> CaptureAsync(CancellationToken ct = default) => OnUi(Capture, ct);

    private SKBitmap? Capture()
    {
        var windows = Windows();
        if (windows.Length == 0)
        {
            // 窗口切换期间也必须覆盖客户端上一帧，尤其不能在锁屏后继续展示旧内容。
            var blank = new SKBitmap(1, 1);
            blank.Erase(new SKColor(35, 38, 45));
            return blank;
        }
        var area = SizeOf(windows);
        if (area.W < 1 || area.H < 1) return null;
        var image = new SKBitmap(area.W, area.H, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var canvas = new SKCanvas(image);
        canvas.Clear(new SKColor(35, 38, 45));
        foreach (var window in windows)
        {
            using var frame = window.GetLastRenderedFrame();
            if (frame is null) continue;
            using var pixels = frame.Lock();
            var info = new SKImageInfo(pixels.Size.Width, pixels.Size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var layer = new SKBitmap();
            layer.InstallPixels(info, pixels.Address, pixels.RowBytes);
            var p = Origin(area, window);
            canvas.DrawBitmap(layer, (float)p.X, (float)p.Y);
        }
        return image;
    }

    public Task<bool> SendAsync(DesktopInput input, CancellationToken ct = default) => OnUi(() =>
    {
        var windows = Windows();
        if (_pressed != null && !windows.Contains(_pressed)) _pressed = null;
        if (windows.Length == 0) return false;
        var area = SizeOf(windows);
        var active = ActiveWindow(windows);
        var window = active;
        if (input.Kind is not ("key" or "text"))
        {
            // 提示窗不会抢键盘焦点。只有指针落在卡片里才由它接收点击，拖动继续发给原窗口。
            window = input.Kind is "move" or "up" && _pressed != null ? _pressed :
                windows.LastOrDefault(w => w is HotkeyToastWindow && w.IsHitTestVisible &&
                    new Rect(Origin(area, w), w.ClientSize).Contains(new Point(input.X, input.Y))) ?? active;
            if (_hovered != window && _hovered is { IsVisible: true } previous && windows.Contains(previous))
                previous.MouseMove(new Point(-1, -1));
            _hovered = window;
        }
        if (window is not { IsVisible: true }) return false;
        // Headless 打开新弹窗时可能仍聚焦在父窗口。没有子控件接收按键时，由弹窗自己处理 Esc 等按键。
        if (input.Kind is "key" or "text" && !window.IsKeyboardFocusWithin)
        {
            window.Focusable = true;
            window.Focus();
        }
        var origin = Origin(area, window);
        var point = new Point(input.X - origin.X, input.Y - origin.Y);
        var mods = (input.Ctrl ? RawInputModifiers.Control : RawInputModifiers.None)
            | (input.Alt ? RawInputModifiers.Alt : RawInputModifiers.None)
            | (input.Shift ? RawInputModifiers.Shift : RawInputModifiers.None);
        switch (input.Kind)
        {
            case "down" when window is VoicePopupWindow && !new Rect(window.ClientSize).Contains(point):
                // 桌面由系统失焦关闭独立小爱窗。宿主捕获了整块画布，需在这里补上窗外点击。
                _pressed = null;
                window.Close();
                return false;
            case "down":
                window.MouseMove(point, mods);
                if (!window.IsVisible) break;
                _pressed = window;
                _right = input.Right;
                DeferredPressMilliseconds = Math.Max(0, input.HoldMilliseconds);
                window.MouseDown(point, _right ? MouseButton.Right : MouseButton.Left, mods);
                break;
            case "move":
                if (_pressed != null) mods |= _right ? RawInputModifiers.RightMouseButton : RawInputModifiers.LeftMouseButton;
                window.MouseMove(point, mods);
                break;
            case "up":
                if (_pressed == window) window.MouseUp(point, _right ? MouseButton.Right : MouseButton.Left, mods);
                _pressed = null;
                DeferredPressMilliseconds = 0;
                break;
            case "wheel":
                window.MouseWheel(point, new Vector(0, Math.Clamp(input.Delta, -12, 12)), mods);
                break;
            case "text" when !string.IsNullOrEmpty(input.Value):
                window.KeyTextInput(input.Value);
                break;
            case "key" when Enum.TryParse<Key>(input.Value, true, out var key) && Enum.IsDefined(key):
                if (GlobalHotkeyService.Backend.Handle(key, input, IsTyping(active))) break;
                window.KeyPress(key, mods, PhysicalKey.None, null);
                // Esc 取消、回车确认都可能在 KeyDown 内同步销毁窗口，不能向它或下层窗口补发 KeyUp。
                if (window.IsVisible) window.KeyRelease(key, mods, PhysicalKey.None, null);
                break;
        }
        return input.Kind is not ("key" or "up") && IsTyping(active);
    }, ct, input.Kind is "key" or "up" ? () => IsTyping(ActiveWindow(Windows())) : null);

    public void Dispose()
    {
        _stop.Cancel();
        if (_thread.Join(TimeSpan.FromSeconds(4))) _stop.Dispose();
    }
}
