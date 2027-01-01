using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Island.Core.Alerts;
using Island.Core.Audio;
using Island.Core.Controls;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Media;
using Island.Core.Pc;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Core.Time;
using Island.Desktop;
using Island.Windows.Audio;
using Island.Windows.Displays;
using Island.Windows.Pc;
using Island.Windows.Shell;
using Island.Windows.Windowing;

namespace Island.Windows.Tests;

[Collection("Windows")]
public class CardPageTests
{
    [Fact]
    public void Card_opens_on_the_song_and_the_overview_is_one_page_on() => Run(() =>
    {
        using var desk = new Desk(styled: true);
        desk.Expand(true);
        Fits(desk.Details);
        Assert.Equal("Nothing is going on", desk.Open.Tasks.ToolNote.Text); // Never an empty card.

        desk.Pc.Apply(true);
        desk.Play(null);
        desk.Report("one");
        Settle(desk);
        Fits(desk.Details);
        Assert.Equal((CardPage.Main, 1), (desk.Details.Page, desk.Open.Tasks.RowCount)); // A song does not take the page away.
        Assert.False(desk.Open.Media.IsVisible);
        Assert.True(Top(desk.Open.Tasks) < Top(desk.Open.Home));

        desk.Expand(false);
        desk.Expand(true);
        Settle(desk);
        Fits(desk.Details);
        Assert.Equal(CardPage.Music, desk.Details.Page);
        Assert.Same(desk.Open.MusicButton, desk.Open.TabStrip.Children[0]);
        Assert.True(desk.Open.Media.IsVisible);
        Assert.False(desk.Open.Tasks.IsVisible || desk.Open.Home.IsVisible); // The song has it to itself.
        Assert.Equal(0, desk.Open.Tasks.RowCount);
        desk.Media.Publish(null, null);
        Settle(desk);
        Fits(desk.Details);
        Assert.Equal((CardPage.Main, false), (desk.Details.Page, desk.Open.MusicButton.IsVisible));

        desk.Expand(false);
        desk.Play(null);
        Report(desk.Tasks, "two", TaskState.Waiting);
        desk.Expand(true);
        Assert.Equal(CardPage.Main, desk.Details.Page); // A question comes before the song.

        double Top(FrameworkElement part)
        {
            desk.Open.UpdateLayout();
            return part.TranslatePoint(default, desk.Open).Y;
        }
    });

    [Theory]
    [InlineData(TaskState.Succeeded, false)]
    [InlineData(TaskState.Finished, false)]
    [InlineData(TaskState.Running, false)]
    [InlineData(TaskState.Waiting, true)]
    [InlineData(TaskState.Failed, true)]
    public void Overview_makes_room_only_for_a_task_that_needs_someone(TaskState state, bool shown) => Run(() =>
    {
        using var desk = new Desk(styled: true);
        desk.Pc.Apply(true);
        desk.Expand(true);
        Report(desk.Tasks, "one", state);
        desk.Windows.Refresh();
        Settle(desk);
        Fits(desk.Details);
        Assert.Equal((CardPage.Main, shown, shown ? 1 : 0), (desk.Details.Page, desk.Open.Tasks.IsVisible, desk.Open.Tasks.RowCount));
        Assert.True(desk.Open.Home.IsVisible);
        Assert.Single(desk.Tasks.Snapshot.Items); // The Tasks window still has it.
        desk.Windows.SetRedacted(true);
        Assert.Equal(shown, desk.Open.Tasks.IsVisible);
    });

    [Fact]
    public void Resting_on_a_symbol_opens_its_page() => Run(() =>
    {
        using var desk = new Desk();
        desk.Play(null);
        desk.Pc.Apply(true);
        desk.Notes.Apply(true);
        desk.Shelf.Apply(true);
        desk.Windows.Refresh();
        desk.Expand(true);
        Enter(desk.Open.ShelfButton); // The card opened under the pointer.
        WritingTests.Wait(250);
        Assert.Equal(CardPage.Music, desk.Details.Page);
        Enter(desk.Open.MainButton);
        Assert.Equal(CardPage.Music, desk.Details.Page); // Only passing.
        WritingTests.Wait(250);
        Assert.Equal(CardPage.Main, desk.Details.Page);
        Enter(desk.Open.ShelfButton);
        Leave(desk.Open.ShelfButton);
        WritingTests.Wait(250);
        Assert.Equal(CardPage.Main, desk.Details.Page);
        Enter(desk.Open.ShelfButton);
        WritingTests.Wait(250);
        Assert.Equal(CardPage.Shelf, desk.Details.Page);
        Enter(desk.Open.NotesButton);
        desk.Expand(false);
        WritingTests.Wait(250);
        desk.Expand(true);
        Assert.Equal(CardPage.Music, desk.Details.Page);

        static void Enter(Button tab) => Raise(tab, System.Windows.Input.Mouse.MouseEnterEvent);

        static void Leave(Button tab) => Raise(tab, System.Windows.Input.Mouse.MouseLeaveEvent);

        static void Raise(Button tab, RoutedEvent what) =>
            tab.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = what });
    });

    [Fact]
    public void Longer_lists_and_timelines_open_inside_the_card() => Run(() =>
    {
        using var desk = new Desk(styled: true);
        desk.Expand(true);
        foreach (string project in (string[])["one", "two", "three", "four", "five"])
        {
            desk.Report(project);
        }

        Settle(desk);
        Fits(desk.Details);
        Button more = desk.Open.Tasks.MoreButton;
        Assert.Equal((3, "Show 2 more"), (desk.Open.Tasks.RowCount, more.Content));
        Click(more);
        Settle(desk);
        Fits(desk.Details);
        Assert.Equal((5, "Show fewer"), (desk.Open.Tasks.RowCount, more.Content));
        double before = desk.Open.Destination.Height;
        Click(Find(desk.Open.Tasks).OfType<Button>().First(b => Equals(b.Tag, "Timeline")));
        Settle(desk);
        Fits(desk.Details);
        Assert.True(desk.Open.Destination.Height > before);

        desk.Expand(false);
        desk.Expand(true);
        Assert.Equal(3, desk.Open.Tasks.RowCount); // Short again the next time.
    });

    [Fact]
    public void Tabs_are_symbols_that_say_what_they_do() => Run(() =>
    {
        using var desk = new Desk();
        desk.Expand(true);
        Assert.False(desk.Open.Tabs.IsVisible); // Nowhere else to go.

        desk.Controls.Apply(true);
        Assert.True(desk.Open.Tabs.IsVisible);
        Assert.Equal("Overview", AutomationProperties.GetName(desk.Open.MainButton));
        Assert.Equal("Show controls", AutomationProperties.GetName(desk.Open.ControlsButton));
        Click(desk.Open.ControlsButton);
        Assert.Equal("Show overview", AutomationProperties.GetName(desk.Open.MainButton));
        Assert.Equal("Controls", AutomationProperties.GetName(desk.Open.ControlsButton));
        Assert.Equal("Selected", AutomationProperties.GetItemStatus(desk.Open.ControlsButton));
        Assert.Equal("Controls", desk.Open.ControlsButton.ToolTip);
    });

    /// <summary>Song, project and app names must not reach text, tooltips or names, on any page.</summary>
    [Fact]
    public void Counts_only_displays_never_name_anything() => Run(() =>
    {
        using var desk = new Desk();
        desk.Report("secret-project");
        desk.Play(Cover());
        desk.Sensors.Use("secret-app");
        desk.Controls.Apply(true);
        desk.FillPersonal();
        TaskItem task = desk.Tasks.Snapshot.Items.Single();
        Assert.DoesNotContain("secret", Words(desk.Closed));

        desk.Expand(true);
        desk.Windows.ShowAlert(desk.Counts.SurfaceId, Alert(task), true, () => { });
        desk.Windows.ShowAlert(desk.Details.SurfaceId, Alert(task), true, () => { });
        Dictionary<CardPage, string> seen = [];
        Assert.False(desk.Closed.ClipboardButton.IsVisible || desk.Closed.NotesButton.IsVisible); // Everything in them is personal, so there are no such pages.
        foreach (CardPage page in Enum.GetValues<CardPage>())
        {
            Click(Tab(desk.Open, page));
            CardPage closed = page is CardPage.Clipboard or CardPage.Notes ? CardPage.Main : page;
            Click(Tab(desk.Closed, closed));
            Settle(desk);
            Assert.Equal(page, desk.Details.Page);
            Assert.Equal(closed, desk.Counts.Page);
            Assert.DoesNotContain("secret", Tree(desk.Closed));
            Assert.DoesNotContain("Clipboard", Tree(desk.Closed));
            Assert.DoesNotContain("secret", Words(desk.Closed));
            Assert.True(desk.Closed.Inline.IsVisible); // The alert stays in sight on every page.
            Fits(desk.Counts);
            Fits(desk.Details);
            seen[page] = Words(desk.Open);
        }

        // Proves that the check above could have found them.
        Assert.All((string[])["secret-project", "secret-reminder"], w => Assert.Contains(w, seen[CardPage.Main]));
        Assert.Contains("secret-song", seen[CardPage.Music]);
        Assert.Contains("secret-reminder", seen[CardPage.Time]);
        Assert.Contains("secret-event", seen[CardPage.Time]);
        Assert.Contains("secret-thing", seen[CardPage.Notes]);
        Assert.Contains("secret-note", seen[CardPage.Notes]);
        Assert.Contains("secret-file", seen[CardPage.Shelf]);
        Assert.Contains("secret-copy", seen[CardPage.Clipboard]);
        Assert.All(seen.Values, words => Assert.Contains("secret-app", words));

        desk.Windows.HideAlert(desk.Counts.SurfaceId);
        Settle(desk);
        Fits(desk.Counts);
        desk.Expand(false);
        desk.Windows.ShowAlert(desk.Counts.SurfaceId, Alert(task), false, () => { });
        Assert.True(desk.Closed.Banner.IsVisible);
        Assert.DoesNotContain("secret", Words(desk.Closed));
    });

    /// <summary>Colours tell what is playing as well as a title does.</summary>
    [Theory]
    [InlineData(1920, true)]
    [InlineData(360, false)]
    public void Attached_notch_shares_the_cover_only_on_a_trusted_surface(int width, bool hasWave) => Run(() =>
    {
        using var desk = new Desk(width, styled: true, shape: IslandShape.Attached);
        desk.Play(Cover());
        Assert.NotNull(desk.Open.MiniCover.Background);
        Assert.Null(desk.Closed.MiniCover.Background);
        desk.Expand(true);
        Assert.Equal(hasWave, desk.Open.Media.Wave.IsVisible);
        Assert.False(desk.Closed.Media.Wave.IsVisible);
        Assert.Equal((!SystemParameters.HighContrast, false), (desk.Open.IsTinted, desk.Closed.IsTinted));
        Assert.Equal(HorizontalAlignment.Center, desk.Open.Header.HorizontalAlignment);
        Fits(desk.Details);
        Fits(desk.Counts);
        desk.Windows.SetRedacted(true);
        Assert.Null(desk.Open.MiniCover.Background);
        Assert.Null(desk.Open.Media.Cover.Background);
        Assert.DoesNotContain("secret", desk.Open.Summary.Text);
    });

    /// <summary>The black notch keeps its own colours for everything the cover does not decide, also under a light theme.</summary>
    [Fact]
    public void Black_notch_takes_the_covers_colours_and_gives_them_back() => Run(() =>
    {
        using var desk = new Desk(styled: true, shape: IslandShape.Attached);
        Theme.Apply(desk.Open.Resources, IslandTheme.Light);
        desk.Windows.Apply(desk.Applied.Topology, desk.Applied.Settings with { Surface = IslandSurface.Black });
        desk.Play(Cover());
        desk.Controls.Apply(true);
        desk.Expand(true);
        Assert.Equal(!SystemParameters.HighContrast, desk.Open.IsTinted);
        Assert.Equal(((SolidColorBrush)desk.Open.Body.FindResource("Island.Active")).Color, ((SolidColorBrush)desk.Open.Media.Toggle.Background).Color);
        Click(desk.Open.ControlsButton);
        Assert.Equal((false, true), (desk.Open.IsTinted, desk.Open.IsBlack));
        Assert.Equal(Theme.Black.Text, ((SolidColorBrush)desk.Open.Body.FindResource("Island.Text")).Color);
    });

    [Theory]
    [InlineData(PrivacyReason.None, true, true)]
    [InlineData(PrivacyReason.Unsaved, false, true)]
    [InlineData(PrivacyReason.CountsOnly, false, true)]
    [InlineData(PrivacyReason.Mirrored, false, false)] // Others may be watching.
    [InlineData(PrivacyReason.Unverified, false, false)] // Also while Windows is still changing its displays, and while locked.
    public void Songs_can_be_allowed_where_names_are_hidden(PrivacyReason reason, bool usually, bool allowed) => Run(() =>
    {
        using var desk = new Desk();
        IslandFeeds feeds = IslandFeeds.Create(desk.Tasks, desk.Media);
        Assert.Equal(usually, feeds.SongPrivacy(reason) == PrivacyLevel.Details);
        desk.Media.NameEverywhere(true);
        Assert.Equal(allowed, feeds.SongPrivacy(reason) == PrivacyLevel.Details);
        Assert.Equal(allowed && !usually, IslandFeeds.MayNameSongs(reason));
    });

    [Fact]
    public void Showing_songs_names_the_song_and_nothing_else() => Run(() =>
    {
        using var desk = new Desk(styled: true, shape: IslandShape.Attached);
        (Topology topology, IslandSettings settings) = desk.Applied;
        settings = SettingsEditor.UpdateProfile(settings, settings.Profiles[0].Id, p => p with { Overrides = p.Overrides with { Privacy = PrivacyLevel.Generic } });
        desk.Windows.Apply(DisplayPolicy.MatchProfiles(topology, settings), settings);
        desk.Report("secret-project");
        desk.FillPersonal();
        desk.Play(Cover());
        int asked = 0;
        desk.Windows.SongNamesRequested += () => asked++;
        desk.Expand(true);
        Click(desk.Open.MusicButton); // It opened on what is due.
        Click(desk.Closed.MusicButton);
        Settle(desk);
        Fits(desk.Details);
        Assert.True(desk.Open.Media.NamesRow.IsVisible);
        Assert.DoesNotContain("secret", Tree(desk.Open));
        Assert.False(desk.Closed.Media.NamesRow.IsVisible); // This one is not settled, so the choice would change nothing.
        Click(desk.Open.Media.NamesButton);
        Assert.Equal(1, asked);

        desk.Media.NameEverywhere(true);
        Settle(desk);
        Fits(desk.Details);
        Assert.Equal(("secret-song", "secret-artist"), (desk.Open.Media.TitleText.Text, desk.Open.Media.ArtistText.Text));
        Assert.True(desk.Open.Media.Cover.IsVisible && desk.Open.Media.Seek.IsVisible);
        Assert.False(desk.Open.Media.NamesRow.IsVisible);
        Assert.DoesNotContain("secret", Tree(desk.Closed));
        foreach (CardPage page in (CardPage[])[CardPage.Music, CardPage.Main, CardPage.Time, CardPage.Shelf])
        {
            Click(Tab(desk.Open, page));
            string words = Words(desk.Open);
            Assert.All((string[])["secret-project", "secret-reminder", "secret-event", "secret-file"], w => Assert.DoesNotContain(w, words));
        }

        desk.Expand(false);
        desk.Time.Apply(false); // What is due would come first.
        Assert.Equal("secret-song", desk.Open.Summary.Text);
        desk.Windows.SetRedacted(true);
        Assert.DoesNotContain("secret", Words(desk.Open));
    });

    [Fact]
    public void Only_the_open_music_page_with_details_takes_the_covers_colours() => Run(() =>
    {
        using var desk = new Desk();
        desk.Play(Cover());
        desk.Controls.Apply(true);
        Assert.False(desk.Open.IsTinted);
        desk.Expand(true);
        Assert.Equal(!SystemParameters.HighContrast, desk.Open.IsTinted);
        Assert.False(desk.Closed.IsTinted);

        desk.Windows.SetRedacted(true);
        Assert.False(desk.Open.IsTinted);
        desk.Windows.SetRedacted(false);
        Assert.Equal(!SystemParameters.HighContrast, desk.Open.IsTinted);

        Click(desk.Open.ControlsButton);
        Assert.False(desk.Open.IsTinted);
        Click(desk.Open.MainButton);
        Assert.False(desk.Open.IsTinted);
        Click(desk.Open.MusicButton);
        Assert.Equal(!SystemParameters.HighContrast, desk.Open.IsTinted);
        desk.Play(null);
        Assert.False(desk.Open.IsTinted); // This song has no cover.
    });

    /// <summary>With the real styles: no scroll bar for a few pixels, no empty band, no cut names.</summary>
    [Theory]
    [InlineData(1920)]
    [InlineData(296)] // Leaves the narrowest card, 280.
    public void Every_page_is_exactly_as_tall_as_its_content(int width) => Run(() =>
    {
        using var desk = new Desk(width, styled: true);
        desk.Expand(true);
        Settle(desk);
        Fits(desk.Details); // Nothing yet.
        Fits(desk.Counts);

        desk.Expand(false);
        desk.Report("one");
        desk.Expand(true);
        Fits(desk.Details);
        desk.Report("two"); // Arrives while the card is open, which then grows.
        Settle(desk);
        Fits(desk.Details);
        double two = desk.Open.ShapeBounds.Height;
        desk.Tasks.Dismiss(desk.Tasks.Snapshot.Items[0].Key);
        Settle(desk);
        Assert.Equal(two, desk.Open.ShapeBounds.Height); // It never shrinks away from the pointer.

        desk.Play(Cover());
        desk.Controls.Apply(true);
        foreach (CardPage page in (CardPage[])[CardPage.Music, CardPage.Main, CardPage.Controls])
        {
            Click(Tab(desk.Open, page));
            Click(Tab(desk.Closed, page));
            Settle(desk);
            Fits(desk.Details);
            Fits(desk.Counts);
        }

        GlyphButton[] tiles = [.. desk.Open.Controls.Tiles.Children.Cast<UIElement>().Select(c => c as GlyphButton ?? (GlyphButton)((Grid)c).Children[0]).Where(t => t.IsVisible)];
        Assert.Equal(9, tiles.Length);
        Assert.Single(tiles.Select(t => t.ActualHeight).Distinct());
        foreach (TextBlock name in tiles.Select(t => Find(t).OfType<TextBlock>().Single(b => b.Text == t.Label)))
        {
            var free = new TextBlock { Text = name.Text, FontFamily = name.FontFamily, FontSize = name.FontSize, FontWeight = name.FontWeight };
            free.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.True(name.ActualWidth >= free.DesiredSize.Width - 1, $"{name.Text} is cut at {width}.");
        }
    });

    [Fact]
    public void Small_island_counts_beside_a_symbol_and_says_it_in_words() => Run(() =>
    {
        var window = new IslandWindow { ShowActivated = false, Left = 0, Top = 0, Width = 400, Height = 60 };
        window.SetView(IslandView.Compact);
        using var tasks = new TaskHub(TimeProvider.System, Dispatcher.CurrentDispatcher);
        Report(tasks, "one", TaskState.Waiting);
        window.Update(IslandFeeds.Create(tasks), PrivacyReason.None);
        window.Show();
        Assert.Equal(["1"], Shown(168));
        Assert.Equal(["1"], Shown(90));
        Assert.Equal(("1 waiting", "1 waiting"), (AutomationProperties.GetName(window.Summary), AutomationProperties.GetName(window.ShortSummary)));
        Assert.Equal(StatusMark.Attention, window.Sign.Content);
        window.Close();

        string[] Shown(double width)
        {
            window.SetShape(new Rect(0, 0, width, 36));
            window.UpdateLayout();
            return [.. ((TextBlock[])[window.Summary, window.ShortSummary]).Where(t => t.IsVisible).Select(t => t.Text)];
        }
    });

    /// <summary>
    /// The open card shows all of its page, and below the last thing there is only the card's margin.
    /// </summary>
    internal static void Fits(IslandHost host)
    {
        IslandWindow window = Window(host);
        window.UpdateLayout();
        double card = window.Destination.Height;
        if (!host.IsMoving)
        {
            double region = OverlayWindow.GetVisibleBounds(host.Handle)!.Value.Height * 96.0 / OverlayWindow.GetDpi(host.Handle);
            // Clicks outside the card reach what is behind it. The second answer tells a lost shape from a wrong reading.
            Assert.True(Math.Abs(card - region) <= 1, $"{host.Page} is {card} high and takes clicks over {region}. Clipped when asked again: {OverlayWindow.IsClipped(host.Handle)}.");
        }

        ScrollViewer? page = host.Page switch
        {
            CardPage.Shelf or CardPage.Clipboard => Find(host.Page == CardPage.Shelf ? window.Shelf : window.Clips).OfType<ScrollViewer>().FirstOrDefault(),
            _ => window.OtherPages,
        };
        bool list = host.Page is CardPage.Shelf or CardPage.Clipboard;
        Assert.True(list || page!.IsVisible); // A list without rows is not there at all.
        if (host.Page == CardPage.Main && card >= PanelSpec.Expanded.Height.Value - 1)
        {
            return; // The only page with everything on it. It scrolls when even the tallest card is too short.
        }

        Assert.InRange(page is { IsVisible: true } ? page.ScrollableHeight : 0, 0, 0.5);
        double last = Find(window.Card).OfType<FrameworkElement>()
            .Where(e => e.IsVisible && e.ActualHeight > 0 && e is TextBlock or ButtonBase or Slider or Waveform or Border { Background: not null } or Border { Name: "Tool" }) // The last one has its colour from the styles.
            .Max(e => e.TransformToAncestor(window.Shape).Transform(new Point(0, e.ActualHeight)).Y);
        Assert.True(card - last is >= 14 and <= 30, $"{host.Page} is {card} high and its content ends at {last}. The window draws {window.ShapeBounds}.");
    }

    [Fact]
    public void Lost_window_shape_comes_back_with_the_next_change() => Run(() =>
    {
        using var desk = new Desk(styled: true);
        desk.Expand(true);
        Fits(desk.Details);
        OverlayWindow.Unclip(desk.Details.Handle);
        Assert.False(OverlayWindow.IsClipped(desk.Details.Handle));
        desk.Details.SetVisible(true); // Places the card again exactly as it is.
        Fits(desk.Details);
    });

    internal static TaskAlert Alert(TaskItem task) => new(new TaskTransition(Guid.NewGuid(), task, true, DateTimeOffset.UtcNow));

    internal static IslandWindow Window(IslandHost host) => (IslandWindow)HwndSource.FromHwnd(host.Handle).RootVisual;

    internal static GlyphButton Tab(IslandWindow window, CardPage page) => page switch
    {
        CardPage.Music => window.MusicButton, CardPage.Time => window.TimeButton, CardPage.Notes => window.NotesButton, CardPage.Shelf => window.ShelfButton,
        CardPage.Clipboard => window.ClipboardButton, CardPage.Controls => window.ControlsButton, _ => window.MainButton,
    };

    internal static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    internal static IEnumerable<DependencyObject> Find(DependencyObject root) =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root)).Select(i => VisualTreeHelper.GetChild(root, i))
            .SelectMany(child => Find(child).Prepend(child));

    /// <summary>Everything a person or a screen reader could find, hidden or not.</summary>
    internal static string Words(Window window)
    {
        window.UpdateLayout();
        return string.Join('|', Find(window).Prepend(window).SelectMany(e => new[]
        {
            AutomationProperties.GetName(e), AutomationProperties.GetHelpText(e), AutomationProperties.GetItemStatus(e),
            (e as TextBlock)?.Text, (e as TextBox)?.Text, (e as FrameworkElement)?.ToolTip?.ToString(), (e as ContentControl)?.Content as string, (e as Window)?.Title,
        }));
    }

    /// <summary>What assistive technology is told, by walking the same tree.</summary>
    internal static string Tree(Window window)
    {
        window.UpdateLayout();
        return string.Join('|', All(UIElementAutomationPeer.CreatePeerForElement(window)));

        static IEnumerable<string> All(AutomationPeer peer)
        {
            peer.ResetChildrenCache();
            return (peer.GetChildren() ?? []).SelectMany(All).Prepend($"{peer.GetName()} {peer.GetHelpText()} {peer.GetItemStatus()}");
        }
    }

    /// <summary>Two flat colours of our own.</summary>
    internal static BitmapSource Cover()
    {
        byte[] pixels = [.. Enumerable.Range(0, 64 * 64).SelectMany(i => i % 64 < 32 ? new byte[] { 200, 60, 90, 255 } : [40, 120, 250, 255])];
        var cover = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, pixels, 256);
        cover.Freeze();
        return cover;
    }

    internal static void Enter(TextBox box) => box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, Environment.TickCount, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    internal static void Report(TaskHub tasks, string project, TaskState state)
    {
        var run = Guid.NewGuid();
        long step = 0;
        foreach (TaskState next in (TaskState[])[TaskState.Running, state])
        {
            tasks.Report(new TaskReport(Guid.NewGuid(), run, ++step, TaskSource.Synthetic, project, TaskActivity.Build, next, tasks.Now, state == TaskState.Failed && next == state ? 1 : null));
        }
    }

    internal static void Settle(Desk desk)
    {
        long until = Environment.TickCount64 + 5000;
        do
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Thread.Sleep(5);
            Assert.True(Environment.TickCount64 < until, "The controls never answered.");
        }
        while (desk.Details.Page == CardPage.Controls && desk.Controls.Brightness is null);
    }

    internal static void Run(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            failure = Record.Exception(test);
            Dispatcher.CurrentDispatcher.InvokeShutdown();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            throw new InvalidOperationException(failure.Message, failure);
        }
    }

    /// <summary>Two displays, one that shows details and one that only counts, with made-up feeds.</summary>
    internal sealed class Desk : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("IslandTests-").FullName;
        private ClipboardContent? _copied;

        public Desk(int width = 1920, bool styled = false, IslandShape shape = IslandShape.Floating, LyricsHub? lyrics = null, WeatherHub? weather = null)
        {
            IslandHost.KeyboardAccess = (_ => 0, (_, _) => { }); // A test never takes the keyboard from anyone.
            IslandHost.PointerIsIn = _ => false; // Nor does it depend on where the pointer happens to be.
            Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
            Tasks = new TaskHub(TimeProvider.System, dispatcher);
            Controls = new ControlsHub(new ControlSources(() => new Volume(), _ => new Level(), () => new Radio(), () => new Plans(Plan), () => new Modes()), dispatcher);
            var sensors = new SensorHub(() => Sensors, dispatcher);
            sensors.Apply(true);
            Time = new TimeHub(Clock, dispatcher, new ProtectedFile(Path.Combine(_folder, "time")));
            Clips = new ClipboardHub(TimeProvider.System, dispatcher, new ProtectedFile(Path.Combine(_folder, "clips")), () => _copied, data =>
            {
                PutBack.Add(data);
                return ClipboardIsFree;
            });
            Calendar = new CalendarHub(Clock, dispatcher, new ProtectedFile(Path.Combine(_folder, "calendar")), new Server());
            Pc = new PcHub(new PcSources(() => Computer, () => new Sampler(this)), dispatcher);
            Windows = new WindowCoordinator(IslandFeeds.Create(
                Tasks, Media, sensors: sensors, controls: Controls, time: Time, shelf: Shelf, clips: Clips, calendar: Calendar, pc: Pc,
                recording: Recording = new RecordingHub(new RecordingTests.Recorder(), Path.Combine(_folder, "videos"), RecordingClock, dispatcher), lyrics: lyrics, weather: weather, notes: Notes = new NotesHub(new ProtectedFile(Path.Combine(_folder, "notes.bin"))), sites: Sites));
            Sites.Changed += Windows.Refresh;
            Notes.Changed += Windows.Refresh;
            Recording.Changed += Windows.RefreshRecording;
            Pc.Changed += Windows.Refresh;
            Time.Changed += Windows.Refresh;
            Shelf.Changed += Windows.Refresh;
            Clips.Changed += Windows.Refresh;
            Calendar.Changed += Windows.Refresh;
            Tasks.Changed += _ => Windows.Refresh();
            Media.Changed += Windows.Refresh;
            Controls.Changed += Windows.RefreshControls;
            sensors.Changed += Windows.Refresh;
            Windows.SetReliable(true);

            // Heights are in DIPs, so the made-up screens use the scale of the real one they land on.
            var probe = new IslandWindow { ShowActivated = false };
            int dpi = OverlayWindow.GetDpi(new WindowInteropHelper(probe).EnsureHandle());
            probe.Close();
            var bounds = new PixelRect(0, 0, width * dpi / 96, 1080 * dpi / 96);
            var identity = new DisplayIdentity("f", "m");
            var saved = new Surface(new SurfaceId(Guid.NewGuid()), null, bounds, bounds, dpi, true, false, false, identity);
            var id = new ProfileId(Guid.NewGuid());
            IslandSettings settings = SettingsEditor.UpdateProfile(
                SettingsEditor.AddProfile(IslandSettings.Default, identity, id, "Laptop"), id,
                p => p with { Overrides = p.Overrides with { Privacy = PrivacyLevel.Details } }) with { Motion = MotionMode.Off, Shape = shape };
            Surface other = saved with { Id = new SurfaceId(Guid.NewGuid()), Primary = false, Identity = null };
            Applied = (DisplayPolicy.MatchProfiles(new Topology(1, [saved, other]), settings), settings);
            Windows.Apply(Applied.Topology, settings);
            Details = Windows.Hosts.Single(h => h.SurfaceId == saved.Id);
            Counts = Windows.Hosts.Single(h => h.SurfaceId == other.Id);
            if (styled)
            {
                foreach (IslandWindow window in (IslandWindow[])[Open, Closed])
                {
                    window.Resources.MergedDictionaries.Add(
                        (ResourceDictionary)Application.LoadComponent(new Uri("/Island.Desktop;component/Styles.xaml", UriKind.Relative)));
                    Theme.Apply(window.Resources, IslandTheme.Dark);
                }
            }
        }

        public WindowCoordinator Windows { get; }

        public (Topology Topology, IslandSettings Settings) Applied { get; }

        public TaskHub Tasks { get; }

        public MediaHub Media { get; } = new(TimeProvider.System);

        public SitesHub Sites { get; } = new();

        public ControlsHub Controls { get; }

        public Watcher Sensors { get; } = new();

        public ManualClock Clock { get; } = new();

        /// <summary>Records nothing. Its files hold three bytes.</summary>
        public RecordingHub Recording { get; }

        public RecordingTests.Clock RecordingClock { get; } = new();

        public TimeHub Time { get; }

        public ShelfHub Shelf { get; } = new();

        /// <summary>Reads and writes made-up content only. The real clipboard is never used.</summary>
        public ClipboardHub Clips { get; }

        public List<DataObject> PutBack { get; } = [];

        public bool ClipboardIsFree { get; set; } = true;

        public CalendarHub Calendar { get; }

        public NotesHub Notes { get; }

        /// <summary>Off until a test switches it on.</summary>
        public PcHub Pc { get; }

        public MadeUpPc Computer { get; } = new();

        /// <summary>How many samplers are open.</summary>
        public int Samplers { get; private set; }

        private sealed class Sampler : IPcSampler
        {
            private readonly Desk _desk;

            public Sampler(Desk desk)
            {
                _desk = desk;
                _desk.Samplers++;
            }

            public PcLoad Read() => new(24, 41, 12, null, 63);

            public void Dispose() => _desk.Samplers--;
        }

        /// <summary>The active power plan. Read when the controls open.</summary>
        public string Plan { get; set; } = "Balanced";

        public IslandHost Details { get; }

        public IslandHost Counts { get; }

        public IslandWindow Open => Window(Details);

        public IslandWindow Closed => Window(Counts);

        public void Expand(bool open)
        {
            Assert.True(Details.TrySetExpanded(open));
            Assert.True(Counts.TrySetExpanded(open));
        }

        public void Play(BitmapSource? cover) => Media.Publish(
            new NowPlaying("secret-song", "secret-artist", true, true, true, true, true, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(200), Media.Now), cover);

        public void Copy(ClipboardContent content)
        {
            _copied = content;
            Finish(Clips.ReadAsync());
        }

        /// <summary>Makes empty files and puts them on the shelf.</summary>
        public string[] Keep(params string[] names)
        {
            string[] paths = [.. names.Select(n => Path.Combine(_folder, n))];
            foreach (string path in paths)
            {
                File.WriteAllText(path, string.Empty);
            }

            Finish(Shelf.AddAsync(paths));
            return paths;
        }

        /// <summary>One event in 28 minutes and one later today.</summary>
        public void Subscribe()
        {
            Finish(Calendar.ApplyAsync(true));
            Finish(Calendar.SetLinkAsync("https://calendar.example/secret-link.ics"));
            Assert.Equal(2, Calendar.Events.Count);
        }

        /// <summary>One of everything that must stay off a display without details.</summary>
        public void FillPersonal()
        {
            Time.Apply(true);
            Assert.True(Time.AddReminder("secret-reminder one", Clock.Local.AddMinutes(1), ReminderRepeat.None));
            Assert.True(Time.AddReminder("secret-reminder two", Clock.Local.AddDays(2), ReminderRepeat.None));
            Clock.Now += TimeSpan.FromMinutes(2);
            Time.Refresh();
            Subscribe();
            Shelf.Apply(true);
            Keep("secret-file.txt");
            Clips.Apply(true);
            Copy(new ClipboardContent(Text: "secret-copy"));
            Pc.Apply(true);
            Notes.Apply(true);
            Assert.True(Notes.Add("secret-thing"));
            Notes.Write("secret-note");
        }

        public static void Finish(Task task)
        {
            long until = Environment.TickCount64 + 5000;
            while (!task.IsCompleted)
            {
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Assert.True(Environment.TickCount64 < until, "It never finished.");
            }

            task.GetAwaiter().GetResult();
        }

        public void Report(string project) => CardPageTests.Report(Tasks, project, TaskState.Failed);

        public void Dispose()
        {
            Recording.Dispose(); // First, because it finishes its file.
            Windows.Dispose();
            Controls.Dispose();
            Time.Dispose();
            Clips.Dispose();
            Calendar.Dispose();
            Pc.Dispose();
            Tasks.Dispose();
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>4 May 2026, 9:00, in a place without summer time. Moves only when told.</summary>
    internal sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 5, 4, 9, 0, 0, TimeSpan.Zero);

        public DateTime Local => Now.DateTime;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Server : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage { Content = new StringContent("""
                BEGIN:VCALENDAR
                BEGIN:VEVENT
                UID:1
                SUMMARY:secret-event one
                DTSTART:20260504T093000Z
                DTEND:20260504T100000Z
                END:VEVENT
                BEGIN:VEVENT
                UID:2
                SUMMARY:secret-event two
                DTSTART:20260504T150000Z
                DTEND:20260504T160000Z
                END:VEVENT
                END:VCALENDAR
                """) });
    }

    /// <summary>A laptop at 88% on Wi-Fi.</summary>
    internal sealed class MadeUpPc : IPcWatcher
    {
        private PcStatus _status = new(88, false, NetworkLink.Wireless);

        public event Action? Changed;

        public PcStatus Read() => _status;

        public void Become(PcStatus status)
        {
            _status = status;
            Changed?.Invoke();
        }

        public void Dispose()
        {
        }
    }

    internal sealed class Watcher : ISensorWatcher
    {
        private SensorUse _use = SensorUse.None;

        public event Action? Changed;

        public SensorUse Read() => _use;

        public void Use(string app)
        {
            _use = new SensorUse(app, app);
            Changed?.Invoke();
        }

        public void Dispose()
        {
        }
    }

#pragma warning disable CS0067 // These never change by themselves.
    private sealed class Volume : IOutputVolume
    {
        public event Action? Changed;

        public VolumeState? Read() => new(40, false);

        public void SetPercent(int percent) => throw new InvalidOperationException("Nobody asked for this.");

        public void SetMuted(bool muted) => throw new InvalidOperationException("Nobody asked for this.");

        public void Dispose()
        {
        }
    }

    private sealed class Level : IBrightness
    {
        public event Action<int>? Changed;

        public int? Read() => 70;

        public void Write(int percent) => throw new InvalidOperationException("Nobody asked for this.");

        public void Dispose()
        {
        }
    }

    private sealed class Radio : IRadios
    {
        public event Action? Changed;

        public Task<RadioStates> ReadAsync() => Task.FromResult(new RadioStates(RadioStatus.On, RadioStatus.Off));

        public Task SetAsync(RadioKind kind, bool on) => throw new InvalidOperationException("Nobody asked for this.");

        public void Dispose()
        {
        }
    }

    private sealed class Modes : IPowerModes
    {
        private Island.Core.Controls.PowerMode _mode = Island.Core.Controls.PowerMode.Efficiency;

        public event Action? Changed { add { } remove { } }

        public PowerModeState? Read() => new(_mode, false, false);

        public void Activate(Island.Core.Controls.PowerMode mode) => _mode = mode;

        public void Dispose()
        {
        }
    }

    private sealed class Plans(string active) : IPowerPlans
    {
        public event Action? Changed;

        public IReadOnlyList<PowerPlan> Read() => [new(Guid.NewGuid(), active, true), new(Guid.NewGuid(), "Other", false)];

        public void Activate(Guid plan) => throw new InvalidOperationException("Nobody asked for this.");

        public void Dispose()
        {
        }
    }
#pragma warning restore CS0067
}
