using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Island.Core.Geometry;
using Island.Core.Media;
using Island.Core.Pc;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Core.Time;
using Island.Core.Weather;

namespace Island.Desktop;

/// <summary>
/// The overview: the time, what is going on, how busy the PC is and a place for files. Without details it only counts
/// and names nothing. The load is measured only while this page can be seen.
/// </summary>
internal partial class HomeView : UserControl
{
    private static readonly TimeSpan Focus25 = TimeSpan.FromMinutes(25);

    private readonly Ticker _clock, _digits;
    private IslandFeeds? _feeds;
    private IReadOnlyList<PlayerSite> _sites = [];
    private bool _details, _narrow;

    public HomeView()
    {
        InitializeComponent();
        _clock = new Ticker(this, () => _feeds is null ? null : TimeText.UntilNextMinute(_feeds.Time.Now), ShowClock);
        _digits = new Ticker(this, () => _feeds?.Time is { IsTimerOver: false, Timer: { } timer } time ? timer.NextChangeAt(time.Now) : null, ShowTimer);
        IsVisibleChanged += (_, _) =>
        {
            _feeds?.Pc.SetViewer(this, IsVisible);
            _feeds?.Weather?.SetViewer(this, IsVisible);
        };
    }

    /// <summary>Someone wants to see more of one thing.</summary>
    public event Action<CardPage>? PageRequested;

    public event Action? SettingsRequested;

    public event Action<PlayerSite>? SiteRequested;

    /// <summary>On the desktop, files belong to the desktop itself.</summary>
    public bool IsWidget { get; set; }

    internal bool HasTimer => _clock.IsRunning || _digits.IsRunning;

    /// <summary>Call only while the page is open.</summary>
    public void Update(IslandFeeds feeds, PrivacyReason reason)
    {
        if (_feeds is null)
        {
            feeds.Pc.Sampled += ShowLoad;
        }

        (_feeds, _details) = (feeds, reason == PrivacyReason.None);
        ShowClock();
        ShowTasks(feeds.Tasks.Snapshot);
        CardContent offers = feeds.Offers(reason);
        NextTile.Visibility = Show(feeds.Time.IsEnabled || (_details && feeds.Calendar.IsEnabled));
        TimerTile.Visibility = Show(feeds.Time.IsEnabled);
        ShowNext();
        ShowTimer();
        ShowStatus(feeds.Pc.Status);
        ShowLoad();
        ShowShelf(offers.Shelf, feeds.Shelf.Shelf.Items.Count);
        ShowWeather();
        ShowSites(_details ? feeds.Sites?.Sites ?? [] : []);
        PrivacyRow.Visibility = Show(!_details);
        PrivacyButton.Content = reason == PrivacyReason.Unsaved ? "Set up" : "Settings";
        AutomationProperties.SetName(PrivacyButton, PrivacyText.Action(reason));
        PrivacyRow.ToolTip = PrivacyText.Message(reason);
        feeds.Pc.SetViewer(this, IsVisible);
        feeds.Weather?.SetViewer(this, IsVisible);
        _clock.Restart();
        _digits.Restart();
    }

    /// <summary>Nothing of a display with details stays in the window.</summary>
    public void Clear()
    {
        if (_feeds is not { } feeds)
        {
            return;
        }

        feeds.Pc.SetViewer(this, false);
        feeds.Weather?.SetViewer(this, false);
        feeds.Pc.Sampled -= ShowLoad;
        _feeds = null;
        TasksTile.State = NextTile.State = WeatherNote.Text = string.Empty;
        AutomationProperties.SetName(TasksTile, string.Empty);
        AutomationProperties.SetName(NextTile, string.Empty);
        AutomationProperties.SetName(WeatherRow, string.Empty);
        ShowSites([]);
        _clock.Restart();
        _digits.Restart();
    }

    private (Dial Dial, TextBlock Label, TextBlock Text)[] Numbers =>
    [
        (ProcessorDial, ProcessorLabel, ProcessorText), (MemoryDial, MemoryLabel, MemoryText),
        (GraphicsDial, GraphicsLabel, GraphicsText), (LastDial, LastLabel, LastText),
    ];

    /// <summary>A narrow card has two tiles in a row.</summary>
    public void SetNarrow(bool narrow)
    {
        _narrow = narrow;
        ShowTimer();
        WeatherDays.Visibility = Show(!narrow);
        ShowSites(_sites);
        DateText.Visibility = Show(!narrow);
        Tiles.Columns = narrow ? 2 : 4;
        Tiles.Tallest = narrow ? 78 : double.PositiveInfinity;
        foreach (GlyphButton tile in Tiles.Children)
        {
            tile.IsLow = narrow;
        }

        foreach ((Dial dial, TextBlock label, TextBlock text) in Numbers)
        {
            dial.Width = dial.Height = narrow ? 28 : 44; // Its symbol stands for the name where that has no room.
            label.Visibility = Show(!narrow);
            text.FontSize = narrow ? 12 : 14;
        }
    }

    private void ShowClock()
    {
        if (_feeds?.Time is not { } time)
        {
            return;
        }

        ClockText.Text = TimeText.ShortClock(time.Now, time.Zone);
        AutomationProperties.SetName(ClockText, TimeText.Clock(time.Now, time.Zone));
        DateText.Text = TimeText.Day(time.Now, time.Zone).ToString("dddd, d MMMM", CultureInfo.InvariantCulture);
        ShowNext(); // An event stops being the next one when it starts.
    }

    private void ShowTasks(TaskSnapshot snapshot)
    {
        IslandStatus status = snapshot.Status;
        TaskItem? first = _details ? TaskGroups.Arrange(snapshot.Items).FirstOrDefault() : null;
        string counts = string.Join(" · ", new[]
        {
            (status.Waiting, "waiting"), (status.Active, "running"), (status.Unread, "unread"),
        }.Where(c => c.Item1 > 0).Select(c => $"{c.Item1} {c.Item2}"));
        string most = string.Join(" · ", counts.Split(" · ").Take(2)); // A square has no room for all three.
        TasksTile.IsOn = status.Waiting > 0;
        TasksTile.Glyph = status.Waiting > 0 ? StatusMark.Attention : "\uE9D5";
        TasksTile.Label = first is null ? "Tasks" : first.Project;
        TasksTile.State = first is not null ? $"{TaskText.Describe(first)}{(snapshot.Items.Count > 1 ? $" · {snapshot.Items.Count - 1} more" : string.Empty)}"
            : counts.Length > 0 ? most : "Nothing running";
        AutomationProperties.SetName(TasksTile, $"{TasksTile.Label}: {(first is null && counts.Length > 0 ? counts : TasksTile.State)}. Show tasks");
    }

    private void ShowNext()
    {
        if (_feeds is not { } feeds)
        {
            return;
        }

        // Without details a reminder is only counted and the calendar left out, as on the Time page.
        TimeHub time = feeds.Time;
        CalendarEvent? meeting = _details && feeds.Calendar.IsEnabled ? feeds.Calendar.Next : null;
        (Reminder Reminder, DateTimeOffset Due, bool IsDue)[] reminders = time.IsEnabled ? [.. time.Upcoming] : [];
        bool due = reminders.Any(r => r.IsDue);
        string text, when = string.Empty;
        if (!_details)
        {
            text = reminders.Length == 0 ? "Nothing planned" : reminders.Length == 1 ? "1 reminder" : $"{reminders.Length} reminders";
        }
        else if (reminders.Length > 0 && (meeting is null || due || reminders[0].Due <= meeting.Start))
        {
            (text, when) = (reminders[0].Reminder.Text, reminders[0].IsDue ? "Now" : When(reminders[0].Due));
        }
        else
        {
            (text, when) = meeting is null ? ("Nothing planned", string.Empty) : (meeting.Title, When(meeting.Start));
        }

        NextTile.State = text;
        NextTile.Label = when.Length > 0 ? when : "Next";
        NextTile.IsOn = due;
        AutomationProperties.SetName(NextTile, $"Next: {text}{(when.Length > 0 ? $", {when}" : string.Empty)}. Show time");

        string When(DateTimeOffset at) => TimeText.Day(at, time.Zone) == TimeText.Day(time.Now, time.Zone)
            ? TimeText.Clock(at, time.Zone) : TimeText.When(at, time.Now, time.Zone);
    }

    private void ShowTimer()
    {
        if (_feeds?.Time is not { } time)
        {
            return;
        }

        TimerTile.IsOn = time.IsTimerOver;
        TimerTile.State = time.IsTimerOver ? "Time’s up" : time.Timer is { } timer ? timer.TextAt(time.Now) : "Focus";
        TimerTile.Label = time.Timer is null && !time.IsTimerOver ? "25 min" : "Timer";
        TimerTile.ToolTip = time.Timer is null ? "Start 25 minutes" : "Show timer";
        AutomationProperties.SetName(TimerTile, time.Timer is null ? "Start a focus timer of 25 minutes" : "Show timer");
    }

    private void ShowStatus(PcStatus status)
    {
        BatteryPart.Visibility = Show(status.Battery is not null);
        BatteryText.Text = status.Battery is { } percent ? $"{percent}%" : string.Empty;
        BatteryGlyph.Content = PcGlyphs.Battery(status);
        BatteryGlyph.SetResourceReference(ForegroundProperty, PcGlyphs.BatteryBrush(status));
        AutomationProperties.SetName(BatteryGlyph, status.DescribeBattery());
        NetworkGlyph.Content = PcGlyphs.Network(status.Network);
        NetworkGlyph.ToolTip = status.DescribeNetwork();
        AutomationProperties.SetName(NetworkGlyph, status.DescribeNetwork());
    }

    private void ShowLoad()
    {
        if (_feeds?.Pc is not { } pc)
        {
            return;
        }

        PcLoad? load = pc.Load;
        Set(ProcessorPart, ProcessorDial, ProcessorText, "CPU", load?.Processor, "%");
        Set(MemoryPart, MemoryDial, MemoryText, "RAM", load?.Memory, "%");
        Set(GraphicsPart, GraphicsDial, GraphicsText, "GPU", load?.Graphics, "%");
        bool warm = load?.Celsius is not null;
        int? last = warm ? load!.Celsius : load?.Disk;
        LastLabel.Text = warm ? "Temp" : "Disk";
        LastDial.Glyph = warm ? "\uE9CA" : "\uEDA2";
        LastDial.SetResourceReference(Dial.BrushProperty, last >= (warm ? 85 : 90) ? "Island.Waiting" : "Island.Good");
        Set(LastPart, LastDial, LastText, LastLabel.Text, last, warm ? "°C" : "%");

        static void Set(Border part, Dial dial, TextBlock text, string name, int? value, string unit)
        {
            part.ToolTip = name;
            dial.Value = value ?? double.NaN;
            text.Text = value is null ? "–" : $"{value}{unit}";
        }
    }

    /// <summary>The weather names nobody, but the place says where the user is, so only a display with details names it.</summary>
    private void ShowWeather()
    {
        WeatherHub? weather = _feeds?.Weather;
        WeatherRow.Visibility = Show(weather?.Place is not null);
        WeatherDays.Children.Clear();
        if (weather?.Place is not { } place)
        {
            WeatherNote.Text = string.Empty;
            return;
        }

        WeatherReport? report = weather.Report;
        bool metric = RegionInfo.CurrentRegion.IsMetric;
        WeatherSky.Sky = report is null ? Sky.Cloudy : WeatherText.SkyOf(report.Code);
        WeatherSky.IsNight = report?.IsNight == true;
        WeatherNow.Visibility = Show(report is not null);
        WeatherNow.Text = report is null ? string.Empty : WeatherText.Degrees(report.Celsius, metric);
        WeatherWords.Text = report is null ? "Weather" : WeatherText.Describe(report.Code);
        WeatherDay? today = report?.Days.FirstOrDefault();
        string range = today is null ? string.Empty : $"{WeatherText.Degrees(today.High, metric)} / {WeatherText.Degrees(today.Low, metric)}";
        WeatherNote.Text = report is null ? weather.HasFailed ? "Not available right now" : "Loading…"
            : string.Join(" · ", new[] { _details ? place.Name : string.Empty, range }.Where(p => p.Length > 0));
        AutomationProperties.SetName(WeatherRow, $"{WeatherWords.Text} {WeatherNow.Text} {WeatherNote.Text}");
        foreach (WeatherDay day in report?.Days.Skip(1) ?? [])
        {
            string high = WeatherText.Degrees(day.High, metric);
            var column = new StackPanel { Width = 42, ToolTip = $"{day.Day.ToString("dddd", CultureInfo.InvariantCulture)}: {WeatherText.Describe(day.Code)}, {high} / {WeatherText.Degrees(day.Low, metric)}" };
            var name = new TextBlock { Text = day.Day.ToString("ddd", CultureInfo.InvariantCulture), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center };
            name.SetResourceReference(ForegroundProperty, "Island.Secondary");
            column.Children.Add(name);
            column.Children.Add(new WeatherMark { Sky = WeatherText.SkyOf(day.Code), Width = 16, Height = 16, Margin = new Thickness(0, 1, 0, 0) });
            column.Children.Add(new TextBlock { Text = high, FontSize = 11, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
            WeatherDays.Children.Add(column);
        }
    }

    /// <summary>A letter stands for each site, because asking a site for its picture would tell it about Island before anyone opens it.</summary>
    private void ShowSites(IReadOnlyList<PlayerSite> sites)
    {
        SitesRow.Visibility = Show(sites.Count > 0);
        if (sites.SequenceEqual(_sites) && SitesRow.Children.Count == sites.Count && Equals(SitesRow.Tag, _narrow))
        {
            return; // Buttons that stay keep the keyboard's place.
        }

        (_sites, SitesRow.Tag) = (sites, _narrow);
        SitesRow.Children.Clear();
        foreach (PlayerSite site in sites)
        {
            var mark = new TextBlock { Text = site.Short[..1].ToUpperInvariant(), FontSize = 16, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            mark.SetResourceReference(ForegroundProperty, "Island.Active");
            var face = new StackPanel();
            face.Children.Add(mark);
            if (!_narrow)
            {
                var name = new TextBlock { Text = site.Short, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                name.SetResourceReference(ForegroundProperty, "Island.Secondary");
                face.Children.Add(name);
            }

            var button = new Button { Content = face, Height = _narrow ? 38 : 48, MinHeight = 38, Padding = new Thickness(4, 0, 4, 1), Margin = new Thickness(3, 0, 3, 0), ToolTip = site.Name };
            button.SetResourceReference(StyleProperty, "Island.RowButton");
            AutomationProperties.SetName(button, $"Open {site.Name}");
            button.Click += (_, _) => SiteRequested?.Invoke(site);
            SitesRow.Children.Add(button);
        }
    }

    private void ShowShelf(bool offered, int count)
    {
        DropZone.Visibility = Show(offered && !IsWidget);
        DropZone.Glyph = count > 0 ? "\uE8F1" : "\uE72D";
        DropZone.State = count == 0 ? "Drop files" : count == 1 ? "1 item" : $"{count} items";
        DropZone.Label = "Shelf";
        DropZone.ToolTip = count > 0 ? "Drop more, or open it" : "They wait on the shelf";
        AutomationProperties.SetName(DropZone, count > 0 ? $"{DropZone.State} on the shelf. Show shelf" : "Drop files here. Show shelf");
    }

    private void OnTasks(object sender, RoutedEventArgs e) => PageRequested?.Invoke(CardPage.Tasks);

    private void OnTime(object sender, RoutedEventArgs e) => PageRequested?.Invoke(CardPage.Time);

    private void OnShelf(object sender, RoutedEventArgs e) => PageRequested?.Invoke(CardPage.Shelf);

    private void OnSettings(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    private void OnTimer(object sender, RoutedEventArgs e)
    {
        if (_feeds?.Time is { Timer: null } time)
        {
            time.StartTimer(Focus25);
        }
        else
        {
            PageRequested?.Invoke(CardPage.Time);
        }
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>Windows' own symbols for battery and network.</summary>
internal static class PcGlyphs
{
    private const string Levels = "\uE850\uE851\uE852\uE853\uE854\uE855\uE856\uE857\uE858\uE859\uE83F";
    private const string Charging = "\uE85A\uE85B\uE85C\uE85D\uE85E\uE85F\uE860\uE861\uE862\uE83E\uEA93";

    public static string Battery(PcStatus status) => status.Battery is not { } percent ? string.Empty
        : (status.IsCharging ? Charging : Levels)[Math.Clamp((percent + 5) / 10, 0, 10)].ToString();

    public static string BatteryBrush(PcStatus status) =>
        status is { IsCharging: false, Battery: <= 10 } ? "Island.Failure" : status is { IsCharging: false, Battery: <= 20 } ? "Island.Waiting" : "Island.Good";

    public static string Network(NetworkLink link) => link switch
    {
        NetworkLink.Wireless => "\uE701",
        NetworkLink.Wired => "\uE839",
        _ => "\uF384",
    };
}
