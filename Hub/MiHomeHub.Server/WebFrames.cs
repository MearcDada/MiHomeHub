// SPDX-License-Identifier: GPL-3.0-only
using SkiaSharp;

namespace MiHomeHub.Server;

// 同一台 NAS 只有一个界面，多次打开网页不会重复执行定时任务。
// 未变化的帧只回 204，不把桌面缓存到浏览器或磁盘。
internal sealed class WebFrames(DesktopSession session) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1);
    private SKBitmap? _last;
    private byte[]? _png;
    private long _version;
    private long _sampled;

    public async Task<IResult> GetAsync(HttpContext context, long? after, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_png == null || Environment.TickCount64 - _sampled >= 45)
            {
                var current = await session.CaptureAsync(ct);
                if (current is not null)
                {
                    if (_last != null && _last.Info == current.Info &&
                        current.GetPixelSpan().SequenceEqual(_last.GetPixelSpan()))
                        current.Dispose();
                    else
                    {
                        using var png = current.Encode(SKEncodedImageFormat.Png, 100);
                        _png = png.ToArray();
                        _last?.Dispose();
                        _last = current;
                        _version++;
                    }
                    _sampled = Environment.TickCount64;
                }
            }
            if (_png is null || after == _version) return Results.NoContent();
            context.Response.Headers["X-Frame"] = _version.ToString();
            return Results.Bytes(_png, "image/png");
        }
        finally { _gate.Release(); }
    }

    public void Dispose() => _last?.Dispose();
}
