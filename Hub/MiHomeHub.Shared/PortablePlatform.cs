// SPDX-License-Identifier: GPL-3.0-only
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media;
using MiHomeHub.Services;
using MiHomeHub.ViewModels;
using MiHomeHub.Views;

namespace MiHomeHub;

public interface IProtection
{
    byte[] Protect(byte[] data);
    byte[] Unprotect(byte[] data);
}

internal static class PortablePlatform
{
    private static string? _root;
    internal static string DataDirectory => _root ?? throw new InvalidOperationException("未指定应用私有目录");

    internal static void Initialize(string root, IProtection protection)
    {
        _root = Path.GetFullPath(root);
        SecretStore.Initialize(protection);
        AppPaths.TryMigrateLayout();
        PrivacyLockStore.Load();
    }
}

// App 和调试探针引用的两个平台入口。不初始化任何桌面窗口系统。
internal static class Program
{
    internal const string Font = "avares://MiHomeHub/Fonts#Noto Sans CJK SC";
    internal static bool GpuRenderingEnabled => false;
    internal static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false, FrameBufferFormat = Avalonia.Platform.PixelFormat.Bgra8888 })
        .With(new FontManagerOptions
        {
            DefaultFamilyName = Font,
            FontFallbacks = [new FontFallback { FontFamily = new FontFamily(Font) }]
        });
}

public partial class App
{
    private void InitializePortableWindow()
    {
        Resources["DefaultFontFamily"] = new FontFamily(Program.Font);
        var lifetime = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
        var vm = new MainViewModel();
        vm.SyncHotkeyHookState();
        var window = new MainWindow { DataContext = vm };
        lifetime.MainWindow = window;
        RegisterSystemEntries(window);
        window.AddHandler(Thumb.DragStartedEvent, OnThumbDragStarted, RoutingStrategies.Bubble, true);
        window.AddHandler(Thumb.DragCompletedEvent, OnThumbDragCompleted, RoutingStrategies.Bubble, true);
        PrivacyLock.Attach(window);
        PrivacyLock.Unlocked += () => ShowMainWindow(window);
        lifetime.ShutdownRequested += (_, _) => window.AllowSystemShutdown();
    }
}
