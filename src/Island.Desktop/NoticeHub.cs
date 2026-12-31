using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Threading;
using Island.Core.Alerts;

namespace Island.Desktop;

/// <summary>Where notifications of other apps come from. Called away from the dispatcher.</summary>
internal interface INoticeSource : IDisposable
{
    /// <summary>Something about notifications changed. It does not say what, and reading can raise it too.</summary>
    event Action? Touched;

    /// <summary>The numbers of all that are there. Slow.</summary>
    Task<IReadOnlyList<uint>> ReadNumbersAsync();

    /// <summary>Null when there is none with this number.</summary>
    Task<AppNotice?> ReadAsync(uint number);
}

/// <summary>
/// Tells about each new notification once. Windows numbers them upwards, so only the next numbers are looked up, and
/// only after something changed. Nothing is kept. Dispatcher-owned.
/// </summary>
/// <param name="open">Gives null when Windows does not let Island see notifications.</param>
internal sealed class NoticeHub(Func<Task<INoticeSource?>> open, Dispatcher dispatcher) : IDisposable
{
    /// <summary>Other things take numbers as well, so a few can be missing in between.</summary>
    internal const int Ahead = 12;

    private CancellationTokenSource? _watching;

    public event Action<AppNotice>? Arrived;

    public event Action? Changed;

    public bool IsEnabled => _watching is not null;

    /// <summary>Windows refused, or stopped answering.</summary>
    public bool IsRefused { get; private set; }

    /// <summary>Several changes come together. A full look is slow, so it is rare. Shorter in tests.</summary>
    internal (TimeSpan Settle, TimeSpan FullLook) Pauses { get; init; } = (TimeSpan.FromMilliseconds(120), TimeSpan.FromSeconds(30));

    public void Apply(bool enabled)
    {
        if (enabled == IsEnabled)
        {
            return;
        }

        IsRefused = false;
        if (enabled)
        {
            _watching = new CancellationTokenSource();
            _ = WatchAsync(_watching.Token);
        }
        else
        {
            Dispose();
        }

        Changed?.Invoke();
    }

    public void Dispose()
    {
        _watching?.Cancel();
        _watching = null;
    }

    /// <summary>Brings the app to the front, as its icon in the Start menu does.</summary>
    public static void OpenApp(AppNotice notice)
    {
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { $@"shell:AppsFolder\{notice.AppId}" } });
        }
        catch (Win32Exception)
        {
        }
    }

    private Task WatchAsync(CancellationToken stop) => Task.Run(async () =>
    {
        try
        {
            using INoticeSource? source = await open();
            if (source is null)
            {
                Refuse(stop);
                return;
            }

            using var touched = new SemaphoreSlim(0);
            void OnTouched() => touched.Release();
            uint last = (await source.ReadNumbersAsync()).DefaultIfEmpty(0u).Max(); // What is there already is no news.
            source.Touched += OnTouched;
            try
            {
                long looked = Stopwatch.GetTimestamp();
                bool unexplained = false; // Something changed, and no new number was found for it.
                while (true)
                {
                    TimeSpan wait = Pauses.FullLook - Stopwatch.GetElapsedTime(looked);
                    bool news = await touched.WaitAsync(
                        !unexplained ? Timeout.InfiniteTimeSpan : wait > TimeSpan.Zero ? wait : TimeSpan.Zero, stop);
                    if (news)
                    {
                        await Task.Delay(Pauses.Settle, stop);
                        Drain(touched);
                        uint before = last;
                        for (uint number = last + 1; number <= last + Ahead; number++)
                        {
                            if (await source.ReadAsync(number) is { } notice)
                            {
                                last = number;
                                Tell(notice, stop);
                            }
                        }

                        unexplained |= last == before;
                    }
                    else
                    {
                        looked = Stopwatch.GetTimestamp();
                        unexplained = false;
                        foreach (uint number in (await source.ReadNumbersAsync()).Where(n => n > last).Order().ToArray())
                        {
                            last = number;
                            if (await source.ReadAsync(number) is { } notice)
                            {
                                Tell(notice, stop);
                            }
                        }
                    }

                    Drain(touched); // Reading itself raises it.
                }
            }
            finally
            {
                source.Touched -= OnTouched;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or System.IO.IOException)
        {
            Refuse(stop); // The service that keeps them stopped, or access was taken away.
        }
    }, CancellationToken.None);

    private static void Drain(SemaphoreSlim touched)
    {
        while (touched.Wait(0))
        {
        }
    }

    private void Tell(AppNotice notice, CancellationToken stop) => dispatcher.BeginInvoke(() =>
    {
        if (!stop.IsCancellationRequested)
        {
            Arrived?.Invoke(notice);
        }
    });

    private void Refuse(CancellationToken stop) => dispatcher.BeginInvoke(() =>
    {
        if (!stop.IsCancellationRequested)
        {
            IsRefused = true;
            Changed?.Invoke();
        }
    });
}
