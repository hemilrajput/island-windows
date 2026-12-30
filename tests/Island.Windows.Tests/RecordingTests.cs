using System.IO;
using System.Windows.Threading;
using Island.Core.Capture;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Desktop;

namespace Island.Windows.Tests;

/// <summary>Nothing is recorded here: a made-up recorder stands in for Windows.</summary>
[Collection("Windows")]
public sealed class RecordingTests : IDisposable
{
    private static readonly Surface Screen = Make(clone: false);
    private readonly string _folder = Directory.CreateTempSubdirectory("IslandTests-").FullName;
    private readonly Recorder _recorder = new();
    private readonly Clock _clock = new();
    private readonly List<bool> _finished = [];
    private long _free = long.MaxValue;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Same_shortcut_starts_and_stops_and_the_file_is_kept() => LookTests.Run(() =>
    {
        using RecordingHub hub = Create();
        var texts = new List<string>();
        hub.Changed += () => texts.Add(hub.Status.Text);
        hub.Toggle(Screen);
        WaitFor(() => hub.Status.State == RecordingState.Recording);
        Assert.Equal(Screen.Id, hub.Status.Surface);
        _clock.Now += TimeSpan.FromSeconds(65);
        hub.Tick();
        hub.Toggle(Screen);
        hub.Toggle(Screen); // An impatient second press must not start another one.
        Assert.Equal(RecordingState.Saving, hub.Status.State);
        WaitFor(() => _finished.Count == 1);
        Assert.Equal(["Starting recording", "Recording 0:00", "Recording 1:05", "Saving recording", ""], texts);
        Assert.True(_finished[0]);
        Assert.Equal(1, _recorder.Runs);
        Assert.Equal("Island 2026-03-04 05.06.07.mp4", Path.GetFileName(Assert.Single(Directory.GetFiles(_folder))));
    });

    [Fact]
    public void Failed_recording_leaves_no_file_and_the_next_one_works() => LookTests.Run(() =>
    {
        using RecordingHub hub = Create();
        _recorder.Fails = true;
        hub.Toggle(Screen);
        WaitFor(() => _finished.Count == 1);
        Assert.False(_finished[0]);
        Assert.False(hub.Status.IsActive);
        Assert.Empty(Directory.GetFiles(_folder));

        _recorder.Fails = false;
        hub.Toggle(Screen);
        WaitFor(() => hub.Status.State == RecordingState.Recording);
        hub.Stop();
        WaitFor(() => _finished.Count == 2);
        Assert.True(_finished[1]);
    });

    [Fact]
    public void Ends_itself_when_the_display_goes_or_mirrors_or_space_or_time_runs_out() => LookTests.Run(() =>
    {
        using RecordingHub hub = Create();
        Action[] reasons =
        [
            () => hub.Keep(new Topology(2, [])),
            () => hub.Keep(new Topology(2, [Screen with { IsClone = true }])),
            () => { _free = RecordingRules.SmallestFreeSpace - 1; hub.Tick(); _free = long.MaxValue; },
            () => { _clock.Now += RecordingRules.Longest; hub.Tick(); },
        ];
        for (int i = 0; i < reasons.Length; i++)
        {
            hub.Toggle(Screen);
            WaitFor(() => hub.Status.State == RecordingState.Recording);
            hub.Keep(new Topology(2, [Screen, Make(clone: false)])); // Another display changes nothing.
            hub.Tick();
            Assert.Equal(RecordingState.Recording, hub.Status.State);
            reasons[i]();
            WaitFor(() => _finished.Count == i + 1);
            Assert.True(_finished[i]);
        }

        _free = 0;
        hub.Toggle(Screen);
        WaitFor(() => _finished.Count == reasons.Length + 1);
        Assert.False(_finished[^1]);
        Assert.Equal(reasons.Length, _recorder.Runs);
        Assert.Equal(reasons.Length, Directory.GetFiles(_folder).Length); // Each kept its own name.
    });

    [Fact]
    public void Leaving_the_app_waits_until_the_file_is_complete() => LookTests.Run(() =>
    {
        RecordingHub hub = Create();
        hub.Toggle(Screen);
        WaitFor(() => hub.Status.State == RecordingState.Recording);
        hub.Dispose();
        Assert.True(hub.Work.IsCompleted);
        Assert.Equal(3, new FileInfo(Assert.Single(Directory.GetFiles(_folder))).Length);
        Assert.Empty(_finished);
    });

    private RecordingHub Create()
    {
        var hub = new RecordingHub(_recorder, _folder, _clock, Dispatcher.CurrentDispatcher, _ => _free);
        hub.Finished += (_, complete) => _finished.Add(complete);
        return hub;
    }

    private static Surface Make(bool clone)
    {
        var bounds = new PixelRect(0, 0, 200, 120);
        return new Surface(new SurfaceId(Guid.NewGuid()), null, bounds, bounds, 96, true, clone, false);
    }

    private static void WaitFor(Func<bool> done)
    {
        DateTime limit = DateTime.UtcNow.AddSeconds(10);
        while (!done() && DateTime.UtcNow < limit)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        Assert.True(done());
    }

    private sealed class Recorder : IRecorder
    {
        public bool Fails { get; set; }

        public int Runs { get; private set; }

        public async Task RecordAsync(Surface surface, Stream file, Action started, CancellationToken stop)
        {
            Runs++;
            file.Write([1]);
            if (Fails)
            {
                throw new InvalidOperationException("made up");
            }

            started();
            await Task.Delay(Timeout.Infinite, stop).ContinueWith(_ => { }, TaskScheduler.Default);
            await Task.Delay(50, CancellationToken.None); // Completing a file takes a moment.
            file.Write([2, 3]);
        }
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.UtcTicks;
    }
}
