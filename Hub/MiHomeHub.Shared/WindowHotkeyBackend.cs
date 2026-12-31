// SPDX-License-Identifier: GPL-3.0-only
using Avalonia.Input;
using MiHomeHub.Models;
using MiHomeHub.Views;

namespace MiHomeHub.Services;

// 宿主只转发应用内的按键。沿用桌面编辑器的键码、账号绑定表和执行事件。
internal sealed class WindowHotkeyBackend : IHotkeyBackend
{
    private bool _enabled;
    private HotkeyBinding[] _bindings = [];
    public bool Available => true;
    public bool Capturing { get; private set; }
    public string? LastRegistrationError => null;
    public event Action<HotkeyBinding>? Triggered;
    public event Action<HotkeyBinding>? Released;
    public event Action<HotkeyCombo>? Captured;
    public event Action<HotkeyModifier>? CaptureProgress;
    public event Action? CaptureCancelled;

    public void Initialize(bool enabled, IEnumerable<HotkeyBinding> bindings) => SetBindings(enabled, bindings);
    public void InstallHook() { }
    public bool EnsureCaptureReady() => true;
    public void BeginCapture() => Capturing = true;
    public void EndCapture() => Capturing = false;
    public void SetEnabled(bool enabled) => _enabled = enabled;

    public void SetBindings(bool enabled, IEnumerable<HotkeyBinding> bindings)
    {
        _enabled = enabled;
        _bindings = bindings.Where(b => b.Enabled && b.VirtualKey > 0).ToArray();
    }

    internal bool Handle(Key key, DesktopInput input, bool typing)
    {
        if (PrivacyLock.IsLocked) return false;
        var modifiers = (input.Ctrl ? HotkeyModifier.Ctrl : 0) |
                        (input.Alt ? HotkeyModifier.Alt : 0) |
                        (input.Shift ? HotkeyModifier.Shift : 0);
        var vk = HotkeyEditorWindow.ToVirtualKey(key);
        if (Capturing)
        {
            if (key == Key.Escape)
            {
                EndCapture();
                CaptureCancelled?.Invoke();
            }
            else if (vk == 0) CaptureProgress?.Invoke(modifiers);
            else
            {
                EndCapture();
                Captured?.Invoke(new HotkeyCombo(modifiers, vk));
            }
            return true;
        }
        if (!_enabled || typing || vk == 0) return false;
        var match = _bindings.FirstOrDefault(b => b.VirtualKey == vk && b.Modifiers == (int)modifiers);
        if (match == null) return false;
        // 长按带来的重复按键不能重复给设备下发动作。
        if (!input.Repeat)
        {
            Triggered?.Invoke(match);
            Released?.Invoke(match);
        }
        return true;
    }
}
