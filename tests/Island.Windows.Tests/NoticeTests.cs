using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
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
        using var hub = new NoticeHub(() => Task.FromResult<INoticeSource?>(source), Dispatcher.CurrentDispatcher) { Pauses = (TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(400)) };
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
        source.Add(501, Notice("next"));
        Until(() => arrived.Count == 5);

        hub.Apply(false);
        Until(() => source.IsDisposed);
        Assert.False(source.IsWatched);
        Pause(50);
        Assert.Equal(["one", "three", "four", "far", "next"], arrived);
    });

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

    /// <summary>Made-up notifications. As with Windows, reading them raises a change too.</summary>
    private sealed class FakeNotices : INoticeSource
    {
        private readonly Dictionary<uint, AppNotice> _all = [];

        public event Action? Touched;

        public AppNotice this[uint number] { set => _all[number] = value; }

        public int FullLooks { get; private set; }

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

        public Task<IReadOnlyList<uint>> ReadNumbersAsync()
        {
            FullLooks++;
            Touched?.Invoke();
            lock (_all)
            {
                return Task.FromResult<IReadOnlyList<uint>>([.. _all.Keys]);
            }
        }

        public Task<AppNotice?> ReadAsync(uint number)
        {
            Touched?.Invoke();
            lock (_all)
            {
                return Task.FromResult(_all.GetValueOrDefault(number));
            }
        }

        public void Dispose() => IsDisposed = true;
    }
}
