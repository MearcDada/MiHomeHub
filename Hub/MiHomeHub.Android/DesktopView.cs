// SPDX-License-Identifier: GPL-3.0-only
using Android.Content;
using Android.Graphics;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using SkiaSharp;

namespace MiHomeHub.Mobile;

/// <summary>设备本地渲染桌面窗口。触摸坐标按绘制时的同一个缩放和平移逆变换。</summary>
internal sealed class DesktopView : View
{
    private readonly MainActivity _owner;
    private readonly DesktopSession _session;
    private readonly Paint _paint = new(PaintFlags.FilterBitmap);
    private readonly RectF _area = new();
    private readonly int _slop;
    private Bitmap? _bitmap;
    private CancellationTokenSource? _loop;
    private long _activeUntil;
    private float _downX, _downY, _lastY, _span, _focusX, _focusY, _offsetX, _offsetY;
    private float _zoom = 1;
    private bool _scroll, _drag, _multi, _typing, _released;
    private InputMethodManager Keyboard => (InputMethodManager)Context!.GetSystemService(Context.InputMethodService)!;

    public DesktopView(MainActivity owner, DesktopSession session) : base(owner)
    {
        _owner = owner;
        _session = session;
        _slop = ViewConfiguration.Get(owner)!.ScaledTouchSlop;
        Focusable = FocusableInTouchMode = true;
        SetBackgroundColor(Color.Rgb(35, 38, 45));
    }

    public void Resume()
    {
        if (_loop != null || _released) return;
        _loop = new CancellationTokenSource();
        _ = RefreshAsync(_loop.Token);
    }

    public void Pause()
    {
        if (_drag) Pointer("up", -10000, -10000);
        _drag = _scroll = _multi = false;
        _loop?.Cancel();
        _loop?.Dispose();
        _loop = null;
    }

    public void Release()
    {
        Pause();
        _released = true;
        _bitmap?.Dispose();
        _bitmap = null;
        _paint.Dispose();
        _area.Dispose();
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        try
        {
            await _session.Ready.WaitAsync(ct);
            long checkTimers = 0;
            while (!ct.IsCancellationRequested)
            {
                using (var frame = await _session.CaptureAsync(ct))
                {
                    ct.ThrowIfCancellationRequested();
                    if (frame is not null) SetFrame(frame);
                }
                if (Environment.TickCount64 >= checkTimers)
                {
                    var running = await _session.HasActiveTimersAsync(ct);
                    ct.ThrowIfCancellationRequested();
                    HubService.Sync(_owner, running);
                    checkTimers = Environment.TickCount64 + 1000;
                }
                await Task.Delay(Environment.TickCount64 < _activeUntil ? 45 : 300, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { _owner.ShowFailure(ex); }
    }

    private void SetFrame(SKBitmap frame)
    {
        if (_bitmap == null || _bitmap.Width != frame.Width || _bitmap.Height != frame.Height)
        {
            _bitmap?.Dispose();
            _bitmap = Bitmap.CreateBitmap(frame.Width, frame.Height, Bitmap.Config.Argb8888!)!;
        }
        var ptr = _bitmap.LockPixels();
        try
        {
            using var pixels = frame.PeekPixels();
            var info = new SKImageInfo(frame.Width, frame.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
            if (!pixels.ReadPixels(info, ptr, _bitmap.RowBytes, 0, 0)) throw new InvalidOperationException("像素转换失败");
        }
        finally { _bitmap.UnlockPixels(); }
        Invalidate();
    }

    private float Scale => _bitmap is null ? 1 : Math.Max(.01f,
        Math.Min((float)Width / _bitmap.Width, (float)Height / _bitmap.Height) * _zoom);

    protected override void OnDraw(Canvas canvas)
    {
        if (_bitmap == null) return;
        var width = Scale * _bitmap.Width;
        var height = Scale * _bitmap.Height;
        var dx = Math.Max(0, (width - Width) / 2);
        var dy = Math.Max(0, (height - Height) / 2);
        _offsetX = Math.Clamp(_offsetX, -dx, dx);
        _offsetY = Math.Clamp(_offsetY, -dy, dy);
        var x = (Width - width) / 2 + _offsetX;
        var y = (Height - height) / 2 + _offsetY;
        _area.Set(x, y, x + width, y + height);
        canvas.DrawBitmap(_bitmap, null, _area, _paint);
    }

    private void Pointer(string kind, float x, float y, double delta = 0, bool right = false, int holdMilliseconds = 0)
    {
        // 用上一帧实际画出的区域，避免键盘弹出、旋转和双指缩放时坐标错位。
        if (_bitmap == null || _area.IsEmpty) return;
        Send(new DesktopInput(kind, (x - _area.Left) * _bitmap.Width / _area.Width(),
            (y - _area.Top) * _bitmap.Height / _area.Height(), delta, Right: right, HoldMilliseconds: holdMilliseconds));
    }

    public override bool OnGenericMotionEvent(MotionEvent? e)
    {
        if (e?.ActionMasked != MotionEventActions.Scroll) return base.OnGenericMotionEvent(e);
        Pointer("wheel", e.GetX(), e.GetY(), e.GetAxisValue(Axis.Vscroll));
        return true;
    }

    public override bool OnHoverEvent(MotionEvent? e)
    {
        if (e?.ActionMasked == MotionEventActions.HoverMove) Pointer("move", e.GetX(), e.GetY());
        else if (e?.ActionMasked == MotionEventActions.HoverExit) Pointer("move", -1, -1);
        return base.OnHoverEvent(e);
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e == null || _bitmap == null) return true;
        var x = e.GetX();
        var y = e.GetY();
        if (e.GetToolType(0) == MotionEventToolType.Mouse)
        {
            switch (e.ActionMasked)
            {
                case MotionEventActions.Down:
                    _drag = true;
                    Pointer("down", x, y, right: (e.ButtonState & MotionEventButtonState.Secondary) != 0);
                    break;
                case MotionEventActions.Move: Pointer("move", x, y); break;
                case MotionEventActions.Up: Pointer("up", x, y); _drag = false; break;
                case MotionEventActions.Cancel: Pointer("up", -10000, -10000); _drag = false; break;
            }
            return true;
        }
        if (e.PointerCount >= 2)
        {
            if (_drag) { Pointer("up", -10000, -10000); _drag = false; }
            var x2 = e.GetX(1);
            var y2 = e.GetY(1);
            var cx = (x + x2) / 2;
            var cy = (y + y2) / 2;
            var span = Math.Max(1, MathF.Sqrt((x-x2)*(x-x2)+(y-y2)*(y-y2)));
            if (_multi && e.ActionMasked == MotionEventActions.Move)
            {
                var zoom = Math.Clamp(_zoom * span / _span, 1f, 6f);
                _offsetX = cx - Width/2f - (_focusX - Width/2f - _offsetX) * zoom / _zoom;
                _offsetY = cy - Height/2f - (_focusY - Height/2f - _offsetY) * zoom / _zoom;
                _zoom = zoom;
                Invalidate();
            }
            _span = span;
            _focusX = cx;
            _focusY = cy;
            _multi = true;
            return true;
        }
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                _multi = _drag = _scroll = false;
                _downX = x;
                _downY = _lastY = y;
                break;
            case MotionEventActions.Move when !_multi:
                if (!_drag && !_scroll && Math.Max(Math.Abs(x-_downX), Math.Abs(y-_downY)) > _slop)
                {
                    _scroll = e.EventTime - e.DownTime < ViewConfiguration.LongPressTimeout
                        && Math.Abs(y-_downY) > Math.Abs(x-_downX);
                    if (!_scroll)
                    {
                        Pointer("down", _downX, _downY, holdMilliseconds: (int)(e.EventTime - e.DownTime));
                        _drag = true;
                    }
                }
                if (_scroll) Pointer("wheel", x, y, (y-_lastY)/Scale/55);
                if (_drag) Pointer("move", x, y);
                if (_scroll) _lastY = y;
                break;
            case MotionEventActions.Up when !_multi && !_scroll:
                if (!_drag) Pointer("down", _downX, _downY, right:e.EventTime-e.DownTime >= ViewConfiguration.LongPressTimeout);
                else Pointer("move", x, y);
                Pointer("up", x, y);
                _drag = false;
                break;
            case MotionEventActions.Cancel when _drag:
                Pointer("up", -10000, -10000);
                _drag = false;
                break;
        }
        return true;
    }

    private async void Send(DesktopInput input)
    {
        if (_released) return;
        try
        {
            _activeUntil = Environment.TickCount64 + 1100;
            var typing = await _session.SendAsync(input);
            if (_released || _loop == null || input.Kind is not ("up" or "key")) return;
            var changed = _typing != typing;
            _typing = typing;
            if (typing && (changed || input.Kind == "up"))
            {
                RequestFocus();
                if (changed) Keyboard.RestartInput(this);
                Keyboard.ShowSoftInput(this, ShowFlags.Implicit);
            }
            else if (!typing && changed)
            {
                Keyboard.HideSoftInputFromWindow(WindowToken, HideSoftInputFlags.None);
                // 弹窗关闭后解除编辑连接，避免输入法把下一次数字快捷键当成文字。
                Keyboard.RestartInput(this);
            }
        }
        catch (Exception ex) { _owner.ShowFailure(ex); }
    }

    public void Back() => Key("Escape");
    private void Key(string name) => Send(new DesktopInput("key", Value: name));
    private void Text(string value) => Send(new DesktopInput("text", Value: value));
    public override bool OnCheckIsTextEditor() => _typing;

    public override IInputConnection? OnCreateInputConnection(EditorInfo? info)
    {
        if (!_typing) return null;
        if (info != null)
        {
            info.InputType = InputTypes.ClassText | InputTypes.TextFlagNoSuggestions;
            info.ImeOptions = (ImeFlags)ImeAction.Done | ImeFlags.NoExtractUi | ImeFlags.NoPersonalizedLearning;
        }
        return new Editor(this);
    }

    public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
    {
        var ctrl = e is { IsCtrlPressed: true } or { IsMetaPressed: true };
        var alt = e?.IsAltPressed == true;
        var asKey = !_typing || ctrl || alt;
        var key = keyCode switch
        {
            Keycode.Del => "Back", Keycode.ForwardDel => "Delete",
            Keycode.Enter or Keycode.NumpadEnter => "Return", Keycode.Escape => "Escape",
            Keycode.DpadLeft => "Left", Keycode.DpadRight => "Right", Keycode.Tab => "Tab",
            Keycode.DpadDown => "Down", Keycode.DpadUp => "Up",
            Keycode.MoveHome => "Home", Keycode.MoveEnd => "End",
            Keycode.PageUp => "PageUp", Keycode.PageDown => "PageDown",
            >= Keycode.F1 and <= Keycode.F12 => keyCode.ToString(),
            >= Keycode.A and <= Keycode.Z when asKey => keyCode.ToString(),
            >= Keycode.Num0 and <= Keycode.Num9 when asKey => "D" + (keyCode - Keycode.Num0),
            >= Keycode.Numpad0 and <= Keycode.Numpad9 when asKey => "NumPad" + (keyCode - Keycode.Numpad0),
            Keycode.Space when asKey => "Space",
            _ => null
        };
        if (key != null) Send(new DesktopInput("key", Value: key, Ctrl: ctrl, Shift: e?.IsShiftPressed == true,
            Alt: alt, Repeat: e?.RepeatCount > 0));
        else if (e?.UnicodeChar is >= 32 and <= 0x10ffff) Text(char.ConvertFromUtf32(e.UnicodeChar));
        else return base.OnKeyDown(keyCode, e);
        return true;
    }

    private sealed class Editor(DesktopView view) : BaseInputConnection(view, true)
    {
        public override bool CommitText(Java.Lang.ICharSequence? text, int newCursorPosition)
        {
            if (text != null) view.Text(text.ToString()!);
            return true;
        }
        public override bool DeleteSurroundingText(int beforeLength, int afterLength)
        {
            for (var i = 0; i < Math.Min(beforeLength, 256); i++) view.Key("Back");
            for (var i = 0; i < Math.Min(afterLength, 256); i++) view.Key("Delete");
            return true;
        }
        public override bool PerformEditorAction(ImeAction actionCode)
        {
            view.Key("Return");
            view.Keyboard.HideSoftInputFromWindow(view.WindowToken, HideSoftInputFlags.None);
            return true;
        }
    }
}
