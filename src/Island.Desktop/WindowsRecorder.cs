using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Island.Core.Capture;
using Island.Core.Displays;
using Island.Windows.Displays;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using WinRT;

namespace Island.Desktop;

/// <summary>
/// Windows Graphics Capture into H.264. Windows keeps its own border around the recorded display, and it is left on:
/// nobody should be recorded without seeing it.
/// </summary>
internal sealed class WindowsRecorder : IRecorder
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromSeconds(1 / 30.0);

    /// <summary>Windows sends nothing while a display stands still, so the last picture is repeated.</summary>
    private static readonly TimeSpan StillTime = TimeSpan.FromMilliseconds(250);

    public Task RecordAsync(Surface surface, Stream file, Action started, CancellationToken stop)
    {
        nint item = CaptureNative.CreateItem(surface.Bounds);
        return item == 0 ? Task.CompletedTask : RecordAsync(item, file, started, stop);
    }

    /// <summary>Takes ownership of the item.</summary>
    internal static async Task RecordAsync(nint captureItem, Stream file, Action started, CancellationToken stop)
    {
        GraphicsCaptureItem item = Take(captureItem, GraphicsCaptureItem.FromAbi);
        using IDirect3DDevice device = Take(CaptureNative.CreateDevice(), MarshalInterface<IDirect3DDevice>.FromAbi);
        global::Windows.Graphics.SizeInt32 size = item.Size;
        (int width, int height) = RecordingRules.Size(size.Width, size.Height);
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(stop);
        using var pictures = new Pictures();
        item.Closed += (_, _) => End();

        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 4, size);
        using GraphicsCaptureSession session = pool.CreateCaptureSession(item);
        int first = 0;
        pool.FrameArrived += (sender, _) =>
        {
            if (sender.TryGetNextFrame() is not { } frame)
            {
                return;
            }

            if (frame.ContentSize.Width != size.Width || frame.ContentSize.Height != size.Height)
            {
                frame.Dispose();
                End(); // The display changed. One file has one size.
                return;
            }

            pictures.Add(frame);
            if (Interlocked.Exchange(ref first, 1) == 0)
            {
                started();
            }
        };

        var source = new MediaStreamSource(new VideoStreamDescriptor(
            VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8, (uint)width, (uint)height)))
        {
            BufferTime = TimeSpan.Zero, IsLive = true,
        };
        source.Starting += (_, e) => e.Request.SetActualStartPosition(TimeSpan.Zero);
        long begun = 0;
        TimeSpan last = -FrameTime;
        bool closing = false;
        source.SampleRequested += async (_, e) => // One at a time: the next request follows the answer to this one.
        {
            MediaStreamSourceSampleRequestDeferral deferral = e.Request.GetDeferral();
            try
            {
                Picture? picture = null;
                try
                {
                    if (begun != 0 && last + FrameTime - Stopwatch.GetElapsedTime(begun) is { Ticks: > 0 } early)
                    {
                        await Task.Delay(early, ended.Token);
                    }

                    picture = await pictures.NextAsync(begun == 0 ? Timeout.InfiniteTimeSpan : StillTime, ended.Token);
                }
                catch (OperationCanceledException) when (begun != 0 && !closing)
                {
                    closing = true;
                    picture = pictures.Latest(); // Once more, so the file lasts until the moment it was stopped.
                }
                catch (OperationCanceledException)
                {
                }

                if (picture is not null) // No sample ends the stream, and the file is completed with what it has.
                {
                    begun = begun == 0 ? Stopwatch.GetTimestamp() : begun;
                    TimeSpan now = Stopwatch.GetElapsedTime(begun);
                    last = now > last ? now : last + TimeSpan.FromTicks(1);
                    MediaStreamSample sample = MediaStreamSample.CreateFromDirect3D11Surface(picture.Surface, last);
                    sample.Processed += (_, _) => picture.Release();
                    e.Request.Sample = sample;
                }
            }
            catch (Exception error) when (error is COMException or ObjectDisposedException)
            {
                End(); // The graphics device was reset or removed.
            }
            finally
            {
                deferral.Complete();
            }
        };

        var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
        profile.Audio = null;
        (profile.Video.Width, profile.Video.Height) = ((uint)width, (uint)height);
        profile.Video.Bitrate = RecordingRules.Bitrate(width, height);
        (profile.Video.FrameRate.Numerator, profile.Video.FrameRate.Denominator) = (30, 1);
        PrepareTranscodeResult work = await new MediaTranscoder { HardwareAccelerationEnabled = true }
            .PrepareMediaStreamSourceTranscodeAsync(source, file.AsRandomAccessStream(), profile);
        if (!work.CanTranscode)
        {
            throw new NotSupportedException($"This display cannot be recorded: {work.FailureReason}.");
        }

        session.StartCapture();
        await work.TranscodeAsync();

        void End()
        {
            try
            {
                ended.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private static T Take<T>(nint pointer, Func<nint, T> wrap)
    {
        try
        {
            return wrap(pointer);
        }
        finally
        {
            _ = Marshal.Release(pointer);
        }
    }

    /// <summary>The newest picture. Windows may reuse its memory only after the encoder is done with it.</summary>
    private sealed class Pictures : IDisposable
    {
        private readonly Lock _gate = new();
        private readonly SemaphoreSlim _fresh = new(0, 1);
        private Picture? _latest;

        public void Add(Direct3D11CaptureFrame frame)
        {
            Picture? old;
            lock (_gate)
            {
                (old, _latest) = (_latest, new Picture(frame));
                if (_fresh.CurrentCount == 0)
                {
                    _ = _fresh.Release();
                }
            }

            old?.Release();
        }

        /// <summary>Waits for a new picture, then gives the latest one there is. The caller releases it.</summary>
        public async Task<Picture?> NextAsync(TimeSpan longest, CancellationToken stop)
        {
            _ = await _fresh.WaitAsync(longest, stop);
            return Latest();
        }

        public Picture? Latest()
        {
            lock (_gate)
            {
                return _latest?.Hold();
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _latest?.Release();
                _latest = null;
            }
        }
    }

    private sealed class Picture(Direct3D11CaptureFrame frame)
    {
        private int _holders = 1;

        public IDirect3DSurface Surface => frame.Surface;

        /// <summary>Only while someone else still holds it.</summary>
        public Picture Hold()
        {
            _ = Interlocked.Increment(ref _holders);
            return this;
        }

        public void Release()
        {
            if (Interlocked.Decrement(ref _holders) == 0)
            {
                frame.Dispose();
            }
        }
    }
}
