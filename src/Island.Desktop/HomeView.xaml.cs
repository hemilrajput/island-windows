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
/// The overview: the day as a clock face, how busy the PC is and a place for files. Without details it names nothing.
/// The load is measured only while this page can be seen.
/// </summary>
internal partial class HomeView : UserControl
{
    private static readonly TimeSpan Focus25 = TimeSpan.FromMinutes(25);

    private readonly Ticker _clock, _digits;
    private IslandFeeds? _feeds;
    private IReadOnlyList<PlayerSite> _sites = [];
    private IReadOnlyList<DayMark> _marks = [];
    private (string Text, string When, bool IsDue) _next = (string.Empty, string.Empty, false);
    private DayMark? _pointed;
    private int? _pull;
    private bool _details;

    public HomeView()
    {
        InitializeComponent();
        _clock = new Ticker(this, () => _feeds is null ? null : TimeText.UntilNextMinute(_feeds.Time.Now), ShowClock);
        _digits = new Ticker(this, () => _feeds?.Time is { IsTimerOver: false, Timer: { } timer } time ? timer.NextChangeAt(time.Now) : null, ShowTimer);
        Day.Pointed += mark =>
        {
            _pointed = mark;
            ShowCentre();
        };
        Day.Pulling += minutes =>
        {
            _pull = minutes;
            ShowCentre();
        };
        Day.Pulled += minutes => _feeds?.Time.StartTimer(TimeSpan.FromMinutes(minutes));
        Day.Clicked += () => OnTime(this, new RoutedEventArgs());
        foreach ((Border part, Liquid level, _, TextBlock text) in Numbers)
        {
            level.Rider = text;
            part.MouseEnter += (_, _) => level.Stir(5);
        }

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
        _marks = Marks(feeds, PrivacyText.WordingOf(reason));
        TasksTile.Visibility = Show(IsWidget); // A card lists the tasks above.
        ShowTasks(feeds.Tasks.Snapshot);
        CardContent offers = feeds.Offers(reason);
        Day.CanPull = feeds.Time.IsEnabled;
        DayCentre.IsHitTestVisible = DayCentre.Focusable = offers.Time;
        TimerButton.Visibility = Show(feeds.Time.IsEnabled);
        ShowClock();
        ShowTimer();
        ShowStatus(feeds.Pc.Status);
        ShowLoad();
        ShowShelf(offers.Shelf, feeds.Shelf.Shelf.Items.Count);
        ShowWeather();
        ShowSites(_details ? feeds.Sites?.Sites ?? [] : []);
        PrivacyRow.Visibility = Show(IsWidget && !_details);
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
        (_marks, _next, _pointed) = ([], (string.Empty, string.Empty, false), null);
        Day.Show([], 0, null, false);
        TasksTile.State = NextText.Text = NextWhen.Text = WeatherNote.Text = string.Empty;
        AutomationProperties.SetName(TasksTile, string.Empty);
        AutomationProperties.SetName(DayCentre, string.Empty);
        AutomationProperties.SetName(WeatherRow, string.Empty);
        ShowSites([]);
        _clock.Restart();
        _digits.Restart();
    }

    private (Border Part, Liquid Level, ContentControl Mark, TextBlock Text)[] Numbers =>
    [
        (ProcessorPart, ProcessorLevel, ProcessorMark, ProcessorText), (MemoryPart, MemoryLevel, MemoryMark, MemoryText),
        (GraphicsPart, GraphicsLevel, GraphicsMark, GraphicsText), (LastPart, LastLevel, LastMark, LastText),
    ];

    /// <summary>A narrow card has the clock face across its width and the levels in a row below.</summary>
    public void SetNarrow(bool narrow)
    {
        WeatherDays.Visibility = Show(!narrow);
        Hero.IsNarrow = narrow;
        Day.Margin = new Thickness(IsWidget && !narrow ? 16 : 9); // Clear of the corners.
        DayCentre.Width = DayCentre.Height = narrow && !IsWidget ? 132 : 112; // And the ring clear of the middle, so it can be pulled.
        ClockText.FontSize = ClockSize;
        NextText.MaxWidth = narrow && !IsWidget ? 116 : 98; // The ring is close at that height.
        foreach ((_, _, ContentControl mark, TextBlock text) in Numbers)
        {
            (mark.FontSize, text.FontSize) = narrow ? (15, 13) : (20, 18); // The symbol stands for the name.
            mark.Margin = narrow ? new Thickness(8, 7, 0, 0) : new Thickness(11, 10, 0, 0);
            text.Margin = narrow ? new Thickness(8, 0, 2, 5) : new Thickness(11, 0, 4, 8);
        }
    }

    private double ClockSize => ClockText.Text.Length > 5 ? 26 : Hero.IsNarrow && !IsWidget ? 34 : 30;

    private void ShowClock()
    {
        ShowNext(); // An event stops being the next one when it starts.
        ShowCentre();
        ShowRing();
    }

    /// <summary>What the ring shows. Reminders and events are personal, a timer is not, and a watched display hears nothing about tasks.</summary>
    private IReadOnlyList<DayMark> Marks(IslandFeeds feeds, TaskWording wording)
    {
        const int Most = 200; // More could not be told apart.
        var marks = new List<DayMark>();
        DateTimeOffset now = feeds.Time.Now;
        if (wording != TaskWording.Neutral)
        {
            foreach (TaskItem task in feeds.Tasks.Snapshot.Items)
            {
                string subject = TaskText.Subject(task, wording);
                marks.AddRange(TaskTimeline.Spans(task, now).Where(s => s.Length is not null || s.State == TaskState.Failed).Select(s => new DayMark(
                    s.State == TaskState.Failed ? DayKind.Failed : s.State == TaskState.Waiting ? DayKind.Waiting : DayKind.Working,
                    s.From, s.From + (s.Length ?? TimeSpan.Zero), subject)));
            }
        }

        if (_details && feeds.Calendar.IsEnabled)
        {
            marks.AddRange(feeds.Calendar.Events.Where(e => !e.IsAllDay && e.End > now).Select(e => new DayMark(DayKind.Event, e.Start, e.End, e.Title)));
        }

        if (_details && feeds.Time.IsEnabled)
        {
            marks.AddRange(feeds.Time.Upcoming.Where(r => !r.IsDue).Select(r => new DayMark(DayKind.Reminder, r.Due, r.Due, r.Reminder.Text)));
        }

        return [.. marks.OrderByDescending(m => m.To).Take(Most)];
    }

    private void ShowRing()
    {
        if (_feeds?.Time is { } time)
        {
            DateTimeOffset now = time.Now;
            Day.Show(
                DayRing.Lay(_marks, now, time.Zone), DayRing.HandAt(now, time.Zone),
                time.IsTimerOver ? null : time.Timer?.RemainingAt(now).TotalMinutes, _marks.Count > 0 && _feeds.Tasks.Snapshot.Status.Active > 0);
        }
    }

    /// <summary>The middle says the time. A timer, something under the pointer or a pull around the ring takes its place.</summary>
    private void ShowCentre()
    {
        if (_feeds?.Time is not { } time)
        {
            return;
        }

        DateTimeOffset now = time.Now;
        string clock = TimeText.ShortClock(now, time.Zone);
        (string Text, string When, bool IsDue) next = _pointed is { } mark ? (mark.Text, Range(mark), false) : _next;
        if (_pull is { } minutes)
        {
            (ClockText.Text, DateText.Text) = minutes == 0 ? ("0 min", "Let go to cancel") : ($"{minutes} min", $"until {At(now.AddMinutes(minutes))}");
            next = default;
        }
        else if (time.IsTimerOver)
        {
            (ClockText.Text, DateText.Text) = ("0:00", "Time’s up");
        }
        else if (time.Timer is { } timer)
        {
            (ClockText.Text, DateText.Text) = (timer.TextAt(now), timer.EndsAt is { } end ? $"until {At(end)}" : "Paused");
            next = _pointed is null ? (clock, string.Empty, false) : next; // The time itself is still worth knowing.
        }
        else
        {
            (ClockText.Text, DateText.Text) = (clock, TimeText.Day(now, time.Zone).ToString("ddd d MMM", CultureInfo.InvariantCulture));
        }

        DateText.SetResourceReference(ForegroundProperty, time.IsTimerOver && _pull is null ? "Island.Waiting" : "Island.Secondary");
        ClockText.FontSize = ClockSize;
        (NextText.Text, NextWhen.Text) = (next.Text ?? string.Empty, next.When ?? string.Empty);
        NextText.SetResourceReference(ForegroundProperty, next.IsDue ? "Island.Waiting" : "Island.Text");
        NextPart.Visibility = Show(NextText.Text.Length > 0);
        NextWhen.Visibility = Show(NextWhen.Text.Length > 0);
        string day = TimeText.Day(now, time.Zone).ToString("dddd, d MMMM", CultureInfo.InvariantCulture);
        string planned = _next.Text.Length > 0 ? $" Next: {_next.Text}{(_next.When.Length > 0 ? $", {_next.When}" : string.Empty)}." : string.Empty;
        string running = time.IsTimerOver ? " Time’s up." : time.Timer is { IsPaused: true } ? " Timer paused." : time.Timer?.EndsAt is { } ends ? $" Timer until {At(ends)}." : string.Empty;
        AutomationProperties.SetName(DayCentre, $"{At(now)}, {day}.{running}{planned} Show time");

        string At(DateTimeOffset at) => TimeText.Clock(at, time.Zone);

        string Range(DayMark of) => of.Kind == DayKind.Working && of.To >= now - TimeSpan.FromMinutes(1) ? $"since {At(of.From)}"
            : of.From == of.To ? At(of.From) : of.Kind is DayKind.Event ? $"{At(of.From)} – {At(of.To)}"
            : $"{At(of.From)} · {TaskTimeline.Length(of.To - of.From)}";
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
        if (!_details)
        {
            _next = (reminders.Length == 0 ? string.Empty : reminders.Length == 1 ? "1 reminder" : $"{reminders.Length} reminders", string.Empty, due);
        }
        else if (reminders.Length > 0 && (meeting is null || due || reminders[0].Due <= meeting.Start))
        {
            _next = (reminders[0].Reminder.Text, reminders[0].IsDue ? "Now" : When(reminders[0].Due), due);
        }
        else
        {
            _next = meeting is null ? (string.Empty, string.Empty, false) : (meeting.Title, When(meeting.Start), false);
        }

        string When(DateTimeOffset at) => TimeText.Day(at, time.Zone) == TimeText.Day(time.Now, time.Zone)
            ? TimeText.Clock(at, time.Zone) : TimeText.When(at, time.Now, time.Zone);
    }

    private void ShowTimer()
    {
        if (_feeds?.Time is not { } time)
        {
            return;
        }

        (string glyph, string does) = time.IsTimerOver ? ("\uE73E", "Dismiss timer") : time.Timer switch
        {
            null => ("\uE916", "Start a focus timer of 25 minutes"),
            { IsPaused: true } => ("\uE768", "Resume timer"),
            _ => ("\uE769", "Pause timer"),
        };
        TimerButton.Content = glyph;
        TimerButton.ToolTip = time.Timer is null ? "Start 25 minutes. Or pull around the ring" : does;
        TimerButton.SetResourceReference(ForegroundProperty, time.IsTimerOver ? "Island.Waiting" : time.Timer is null ? "Island.Active" : "Island.Good");
        AutomationProperties.SetName(TimerButton, does);
        ShowCentre();
        ShowRing();
    }

    private void ShowStatus(PcStatus status)
    {
        BatteryPart.Visibility = Show(status.Battery is not null);
        BatteryText.Text = status.Battery is { } percent ? $"{percent}" : string.Empty;
        BatteryDial.Value = status.Battery ?? double.NaN;
        BatteryDial.SetResourceReference(Dial.BrushProperty, PcGlyphs.BatteryBrush(status));
        BatteryPart.ToolTip = status.DescribeBattery();
        AutomationProperties.SetName(BatteryText, status.DescribeBattery());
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
        Set(ProcessorPart, ProcessorLevel, ProcessorText, "CPU", load?.Processor, "%");
        Set(MemoryPart, MemoryLevel, MemoryText, "RAM", load?.Memory, "%");
        Set(GraphicsPart, GraphicsLevel, GraphicsText, "GPU", load?.Graphics, "%");
        bool warm = load?.Celsius is not null;
        int? last = warm ? load!.Celsius : load?.Disk;
        LastMark.Content = warm ? "\uE9CA" : "\uEDA2";
        LastLevel.SetResourceReference(Liquid.BrushProperty, last >= (warm ? 85 : 90) ? "Island.Waiting" : "Island.Good");
        Set(LastPart, LastLevel, LastText, warm ? "Temperature" : "Disk", last, warm ? "°C" : "%");

        static void Set(Border part, Liquid level, TextBlock text, string name, int? value, string unit)
        {
            part.ToolTip = name;
            level.Value = value ?? double.NaN;
            text.Text = value is null ? "–" : $"{value}{unit}";
            AutomationProperties.SetName(text, $"{name} {text.Text}");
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
        if (sites.SequenceEqual(_sites) && SitesRow.Children.Count == sites.Count)
        {
            return; // Buttons that stay keep the keyboard's place.
        }

        _sites = sites;
        SitesRow.Children.Clear();
        foreach (PlayerSite site in sites)
        {
            var mark = new TextBlock { Text = site.Short[..1].ToUpperInvariant(), FontSize = 16, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            mark.SetResourceReference(ForegroundProperty, "Island.Active");
            // Without a fixed height, which would cut off half a pixel at 125%.
            var button = new Button { Content = mark, MinHeight = 38, Padding = new Thickness(4, 0, 4, 1), Margin = new Thickness(3, 0, 3, 0), ToolTip = site.Name };
            button.SetResourceReference(StyleProperty, "Island.RowButton");
            AutomationProperties.SetName(button, $"Open {site.Name}");
            button.Click += (_, _) => SiteRequested?.Invoke(site);
            SitesRow.Children.Add(button);
        }
    }

    private void ShowShelf(bool offered, int count)
    {
        offered &= !IsWidget;
        DropZone.Visibility = Show(offered);
        DropCount.Visibility = Show(offered && count > 0);
        DropZone.Content = count > 0 ? "\uE8F1" : "\uE72D";
        DropCountText.Text = $"{count}";
        DropZone.ToolTip = count == 0 ? "Drop files on the island" : count == 1 ? "1 item on the shelf" : $"{count} items on the shelf";
        AutomationProperties.SetName(DropZone, $"{DropZone.ToolTip}. Show shelf");
    }

    private void OnTasks(object sender, RoutedEventArgs e) => PageRequested?.Invoke(CardPage.Main);

    private void OnTime(object sender, RoutedEventArgs e) => PageRequested?.Invoke(CardPage.Time);

    private void OnShelf(object sender, RoutedEventArgs e) => PageRequested?.Invoke(CardPage.Shelf);

    private void OnSettings(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    private void OnTimer(object sender, RoutedEventArgs e)
    {
        if (_feeds?.Time is not { } time)
        {
            return;
        }

        if (time.IsTimerOver)
        {
            time.StopTimer();
        }
        else if (time.Timer is null)
        {
            time.StartTimer(Focus25);
        }
        else
        {
            time.TogglePause();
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
