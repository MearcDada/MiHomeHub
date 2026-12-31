// SPDX-License-Identifier: GPL-3.0-only
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using Android.Window;

namespace MiHomeHub.Mobile;

[Activity(Name = "io.mearc.mihomehub.climate.MainActivity", Label = "MiHomeHub", MainLauncher = true,
    Exported = true, LaunchMode = LaunchMode.SingleTop, WindowSoftInputMode = SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden |
        ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout)]
public sealed class MainActivity : Activity
{
    private DesktopView? _view;
    private BackHandler? _back;
    private static readonly Lazy<DesktopSession> Session = new(() => new DesktopSession(
        Path.Combine(Application.Context.FilesDir!.AbsolutePath, "desktop"),
        new DeviceProtection("mihomehub.desktop.v1")));
    internal static DesktopSession Desktop => Session.Value;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var root = new FrameLayout(this);
        if (OperatingSystem.IsAndroidVersionAtLeast(35)) root.SetOnApplyWindowInsetsListener(new Insets());
        _view = new DesktopView(this, Desktop);
        root.AddView(_view, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        SetContentView(root);
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            _back = new BackHandler(this);
            OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(IOnBackInvokedDispatcher.PriorityDefault, _back);
        }
    }

    protected override void OnResume()
    {
        base.OnResume();
        _view?.Resume();
    }

    protected override void OnPause()
    {
        _view?.Pause();
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33) && _back != null)
            OnBackInvokedDispatcher.UnregisterOnBackInvokedCallback(_back);
        _view?.Release();
        _view = null;
        base.OnDestroy();
    }

    internal void ShowFailure(Exception ex)
    {
        if (IsDestroyed || IsFinishing) return;
        SetContentView(new TextView(this)
        {
            Text = "MiHomeHub 无法显示窗口\n" + ex.GetBaseException().GetType().Name,
            Gravity = GravityFlags.Center, TextSize = 16
        });
        Android.Util.Log.Error("MiHomeHub", ex.ToString());
    }

    private sealed class BackHandler(MainActivity host) : Java.Lang.Object, IOnBackInvokedCallback
    {
        public void OnBackInvoked() => host._view?.Back();
    }

    public override bool OnKeyUp(Keycode keyCode, KeyEvent? e)
    {
        if (keyCode != Keycode.Back) return base.OnKeyUp(keyCode, e);
        _view?.Back();
        return true;
    }

    private sealed class Insets : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View? view, WindowInsets? window)
        {
            if (window != null && OperatingSystem.IsAndroidVersionAtLeast(35))
            {
                var area = window.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
                view?.SetPadding(area.Left, area.Top, area.Right, area.Bottom);
            }
            return window!;
        }
    }
}
