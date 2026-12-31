using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Island.Core.Alerts;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Desktop;
using static Island.Windows.Tests.CardPageTests;

namespace Island.Windows.Tests;

[Collection("Windows")]
public class NoticeTests
{
    [Fact]
    public void Each_new_notification_arrives_once_and_old_ones_never() => Run(() =>
    {
        var source = new FakeNotices { [7] = Notice("old") };
        List<string> arrived = [];
        using var hub = new NoticeHub(() => Task.FromResult<INoticeSource?>(source), Dispatcher.CurrentDispatcher) { Pauses = (TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100)) };
        hub.Arrived += n => arrived.Add(n.App);
        hub.Apply(true);
        Until(() => source.IsWatched);
        Assert.Equal(1, source.FullLooks);

        source.Add(8, Notice("one"));
        Until(() => arrived.Count == 1);
        source.Add(10, Notice("three"), Notice("four")); // Something else took number 9.
        Until(() => arrived.Count == 3);
        Pause(500);
        Assert.Equal((1, 11u), (source.FullLooks, source.Last)); // Every change had its number.
        Assert.Equal(["one", "three", "four"], arrived);

        source.Add(500, Notice("far")); // Out of reach, so all are listed once.
        Until(() => arrived.Count == 4);
        Assert.Equal(2, source.FullLooks);
        source.Add(531, Notice("next")); // Thirty numbers went to something else.
        Until(() => arrived.Count == 5);

        hub.Apply(false);
        Until(() => source.IsDisposed);
        Assert.False(source.IsWatched);
        Pause(50);
        Assert.Equal(["one", "three", "four", "far", "next"], arrived);
    });

    [Fact]
    public void Message_right_after_another_change_is_not_lost() => Run(() =>
    {
        // Slack changes the number on its icon first, and the message came while Island still looked for the reason.
        var source = new FakeNotices { [7] = Notice("old") };
        List<string> arrived = [];
        using var hub = new NoticeHub(() => Task.FromResult<INoticeSource?>(source), Dispatcher.CurrentDispatcher) { Pauses = (TimeSpan.FromMilliseconds(5), TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero) };
        hub.Arrived += n => arrived.Add(n.App);
        hub.Apply(true);
        Until(() => source.IsWatched);
        Pause(20);
        source.Slow = TimeSpan.FromMilliseconds(400);
        source.Add(8);
        Until(() => source.FullLooks == 2);
        source.Add(8, Notice("message"));
        Until(() => arrived.Count == 1);
    });

    [Fact]
    public void Banner_takes_the_colours_of_the_app_and_stops_with_it() => Run(() =>
    {
        var window = new IslandWindow { ShowActivated = false, Left = 0, Top = 0, Width = 400, Height = 100 };
        window.SetView(IslandView.Banner);
        window.Show();
        byte[] logo = Logo(Colors.Red, Colors.Blue);
        foreach (PrivacyReason reason in (PrivacyReason[])[PrivacyReason.None, PrivacyReason.Mirrored])
        {
            window.SetAlert(new AppAlert(AppNotice.Create("Mail", "id", ["Anna"], logo), true, DateTimeOffset.UtcNow), reason, inline: false, canOpen: true);
            window.UpdateLayout();
            bool shown = reason == PrivacyReason.None; // Colours would tell which app it is.
            Assert.Equal((shown, shown), (window.BannerHerald.IsVisible, window.BannerLogo.IsVisible));
            if (shown)
            {
                Assert.Equal(2, window.BannerHerald.Colours.Count);
                Assert.Equal(IslandHost.SystemAllowsMotion(), window.BannerHerald.IsMoving);
            }
        }

        window.SetAlert(null, PrivacyReason.None, inline: false);
        Assert.False(window.BannerHerald.IsVisible || window.BannerHerald.IsMoving);
        window.Close();
    });

    /// <summary>A made-up picture with these colours next to each other.</summary>
    internal static byte[] Logo(params Color[] colours)
    {
        var drawing = new DrawingVisual();
        using (DrawingContext context = drawing.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, 64, 64));
            for (int i = 0; i < colours.Length; i++)
            {
                context.DrawRoundedRectangle(new SolidColorBrush(colours[i]), null, new Rect(14 + (i % 2 * 19), 14 + (i / 2 * 19), 16, 16), 5, 5);
            }
        }

        var picture = new RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32);
        picture.Render(drawing);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var stream = new System.IO.MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    [Fact]
    public void Refusal_is_said_and_asked_again_only_when_switched_on_again() => Run(() =>
    {
        int asked = 0, changes = 0;
        INoticeSource? source = null;
        using var hub = new NoticeHub(() => { asked++; return Task.FromResult(source); }, Dispatcher.CurrentDispatcher);
        hub.Changed += () => changes++;
        hub.Apply(true);
        Until(() => hub.IsRefused);
        hub.Apply(true);
        Assert.Equal((1, 2), (asked, changes));
        source = new FakeNotices();
        hub.Apply(false);
        hub.Apply(true);
        Until(() => ((FakeNotices)source).IsWatched);
        Assert.False(hub.IsRefused);
    });

    [Theory]
    [InlineData(PrivacyReason.None, false, "Mail", "Anna · secret-text")]
    [InlineData(PrivacyReason.None, true, "Mail", "New message")]
    [InlineData(PrivacyReason.CountsOnly, false, "Mail", "New notification")]
    [InlineData(PrivacyReason.Unsaved, true, "Mail", "New message")]
    [InlineData(PrivacyReason.Mirrored, false, "New notification", null)]
    [InlineData(PrivacyReason.Unverified, true, "New notification", null)]
    public void Banner_says_who_it_is_from_and_the_text_only_where_it_may(PrivacyReason reason, bool hides, string title, string? note) => Run(() =>
    {
        var window = new IslandWindow { ShowActivated = false, Left = 0, Top = 0, Width = 400, Height = 100 };
        window.SetView(IslandView.Banner);
        window.Show();
        window.SetAlert(new AppAlert(AppNotice.Create("Mail", "id", ["Anna", "secret-text"], [1, 2, 3]), hides, DateTimeOffset.UtcNow), reason, inline: false, canOpen: true);
        window.UpdateLayout();
        string words = Words(window);
        Assert.Contains(title, words);
        Assert.Equal(note is not null, words.Contains("Mail", StringComparison.Ordinal));
        Assert.Equal(note == "Anna · secret-text", words.Contains("secret", StringComparison.Ordinal));
        if (note is not null)
        {
            Assert.Contains(note, words);
        }

        Assert.True(window.BannerSymbol.IsVisible); // That was no picture.
        Assert.False(window.BannerLogo.IsVisible);
        window.Close();
    });

    private static AppNotice Notice(string app) => AppNotice.Create(app, null, ["text"]);

    private static void Until(Func<bool> done)
    {
        long start = Stopwatch.GetTimestamp();
        while (!done())
        {
            Assert.True(Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(10), "It never happened.");
            Pause(10);
        }
    }

    private static void Pause(int milliseconds)
    {
        long start = Stopwatch.GetTimestamp();
        do
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Thread.Sleep(5);
        }
        while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < milliseconds);
    }

    /// <summary>Made-up notifications. As with Windows, reading one that is there raises a change too.</summary>
    private sealed class FakeNotices : INoticeSource
    {
        private readonly Dictionary<uint, AppNotice> _all = [];

        public event Action? Touched;

        public AppNotice this[uint number] { set => _all[number] = value; }

        public int FullLooks { get; private set; }

        /// <summary>How long a full look takes. It misses what comes meanwhile.</summary>
        public TimeSpan Slow { get; set; }

        public uint Last { get { lock (_all) { return _all.Keys.Max(); } } }

        public bool IsWatched => Touched is not null;

        public bool IsDisposed { get; private set; }

        public void Add(uint first, params AppNotice[] notices)
        {
            lock (_all)
            {
                foreach (AppNotice notice in notices)
                {
                    _all[first++] = notice;
                }
            }

            Touched?.Invoke();
        }

        public async Task<IReadOnlyList<uint>> ReadNumbersAsync()
        {
            uint[] all;
            lock (_all)
            {
                all = [.. _all.Keys];
            }

            FullLooks++;
            Touched?.Invoke();
            await Task.Delay(Slow);
            return all;
        }

        public Task<AppNotice?> ReadAsync(uint number)
        {
            AppNotice? found;
            lock (_all)
            {
                found = _all.GetValueOrDefault(number);
            }

            if (found is not null)
            {
                Touched?.Invoke();
            }

            return Task.FromResult(found);
        }

        public void Dispose() => IsDisposed = true;
    }
}
