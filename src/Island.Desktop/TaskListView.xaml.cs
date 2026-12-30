using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Island.Core.Geometry;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Core.Time;

namespace Island.Desktop;

/// <summary>
/// What is going on. The card and the Tasks window share it. Where nothing may be said, the rows are removed, not
/// hidden, so nothing stays in the visual or automation tree.
/// </summary>
internal partial class TaskListView : UserControl
{
    private readonly ObservableCollection<TaskRow> _rows = [];
    private TaskHub? _hub;
    private TaskOrigin? _origin;
    private ClaudeHub? _claude;
    private PrivacyReason? _card; // Set on a card, which has no filter and names projects only where they may appear.
    private bool _all, _alone;

    // Keeps "5 min ago" correct while someone can read it.
    private readonly DispatcherTimer _ages = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };

    public TaskListView()
    {
        InitializeComponent();
        List.ItemsSource = _rows;
        _ages.Tick += (_, _) =>
        {
            if (_hub is { } hub && Window.GetWindow(this)?.WindowState != WindowState.Minimized)
            {
                Refreshes++;
                if (_card is { } reason)
                {
                    UpdateCard(hub, reason, _claude, _alone);
                }
                else
                {
                    Update(hub, hub.Snapshot, PrivacyReason.None, origin: _origin);
                }
            }
        };
        IsVisibleChanged += (_, _) => ScheduleAges();
    }

    /// <summary>The button only appears where a subscriber can open the settings.</summary>
    public event Action? SettingsRequested;

    /// <summary>Asks to show the tasks on a display that allows details.</summary>
    public event Action? PersonalRequested;

    /// <summary>Asks for a made-up task that needs no provider.</summary>
    public event Action? TestRequested;

    public event Action? IntegrationsRequested;

    /// <summary>Lets each row open its timeline.</summary>
    public bool ShowsTimelines { get; set; }

    /// <summary>Row refreshes caused only by the passing of time.</summary>
    internal int Refreshes { get; private set; }

    internal int RowCount => _rows.Count;

    /// <summary>
    /// Too little width for a line with everything on it, so each row drops its age and stacks its actions.
    /// Inherited, because a new row must know it before its first measure. A binding would come later.
    /// </summary>
    public static readonly DependencyProperty IsNarrowProperty = DependencyProperty.RegisterAttached(
        "IsNarrow", typeof(bool), typeof(TaskListView),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetIsNarrow(DependencyObject row) => (bool)row.GetValue(IsNarrowProperty);

    protected override Size MeasureOverride(Size constraint)
    {
        SetValue(IsNarrowProperty, constraint.Width < 360);
        return base.MeasureOverride(constraint);
    }

    /// <summary>The card wants another height, because someone asked for all rows or a timeline.</summary>
    public event Action? Grown;

    /// <summary>Shown tasks that nobody has read.</summary>
    public IReadOnlyList<TaskKey> UnreadKeys => [.. _rows.Where(r => r.Unread).Select(r => r.Key)];

    internal bool HasTimer => _ages.IsEnabled;

    public void Clear()
    {
        _rows.Clear();
        MoreButton.Visibility = Visibility.Collapsed;
        ScheduleAges();
    }

    /// <summary>The card was closed or shows another page.</summary>
    public void Leave()
    {
        _all = false;
        Clear();
        Tool.Visibility = Visibility.Collapsed;
        ToolNote.Text = string.Empty;
    }

    private void ScheduleAges() => _ages.IsEnabled =
        IsVisible && (_rows.Count > 0 || Filtered.Visibility == Visibility.Visible); // A source may move here.

    /// <summary>Replaces the reason until the next update.</summary>
    public void Explain(string text) => Reason.Text = text;

    /// <summary>
    /// The part of a card about what is going on. It takes no room when there is nothing to say. Displays that hide
    /// names still say what happens, and one that others may be watching only that something does.
    /// </summary>
    /// <param name="alone">Nothing else is on the card, so an empty part says so.</param>
    public void UpdateCard(TaskHub hub, PrivacyReason reason, ClaudeHub? claude, bool alone = false)
    {
        (_hub, _card, _claude, _alone) = (hub, reason, claude, alone);
        TaskWording wording = PrivacyText.WordingOf(reason);
        TaskSnapshot snapshot = hub.Snapshot;
        IReadOnlyList<TaskItem> items = wording == TaskWording.Neutral ? [] : TaskGroups.Arrange(snapshot.Items);
        int rest = items.Count - PanelSpec.VisibleRows;
        _all &= rest > 0;
        Synchronise(hub, _all || rest <= 0 ? items : [.. items.Take(PanelSpec.VisibleRows)], wording);
        MoreButton.Visibility = Show(rest > 0);
        MoreButton.Content = _all ? "Show fewer" : $"Show {rest} more";
        bool neutral = wording == TaskWording.Neutral && snapshot.Items.Count > 0;
        bool tool = wording != TaskWording.Neutral && claude is not null
            && (claude.State == ClaudeState.Off || (claude.State == ClaudeState.On && items.Count == 0));
        bool quiet = alone && !neutral && !tool && items.Count == 0;
        Tool.Visibility = Show(neutral || tool || quiet);
        ConnectButton.Visibility = Show(tool && claude!.State == ClaudeState.Off);
        ConnectButton.IsEnabled = claude?.IsBusy != true;
        Tool.Margin = new Thickness(0, 0, 0, items.Count > 0 ? 8 : 0);
        List.Margin = new Thickness(0, 0, 0, -6); // A card has no headings, so the first row starts right at the top.
        ToolNote.Text = tool ? claude!.Note : neutral ? snapshot.Status.GenericText : quiet ? "Nothing is going on" : string.Empty;
        ToolMark.Glyph = tool ? StatusMark.Claude : quiet ? "\uE73E" : "\uE9D5";
        AutomationProperties.SetName(ToolMark, tool ? "Claude Code" : "Tasks");
        Visibility = Show(neutral || tool || quiet || items.Count > 0);
        ScheduleAges();
    }

    private void OnConnect(object sender, RoutedEventArgs e) => _claude?.Connect();

    private void OnMore(object sender, RoutedEventArgs e)
    {
        _all = !_all;
        if (_hub is { } hub && _card is { } reason)
        {
            UpdateCard(hub, reason, _claude, _alone);
            Grown?.Invoke();
        }
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    public void Update(
        TaskHub hub, TaskSnapshot snapshot, PrivacyReason reason, bool offersPersonal = false, TaskOrigin? origin = null)
    {
        _hub = hub;
        _origin = origin;
        bool details = reason == PrivacyReason.None;
        Reason.Text = PrivacyText.Message(reason);
        ChooseButton.Content = PrivacyText.Action(reason);
        ChooseButton.Visibility = SettingsRequested is null ? Visibility.Collapsed : Visibility.Visible;
        PersonalButton.Visibility = offersPersonal ? Visibility.Visible : Visibility.Collapsed;
        Restricted.Visibility = details ? Visibility.Collapsed : Visibility.Visible;
        Empty.Visibility = details && snapshot.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Filtered.Visibility = Visibility.Collapsed;
        if (!details)
        {
            Clear();
            return;
        }

        (TaskKey Key, object Action)? focus = Keyboard.FocusedElement is Button { DataContext: TaskRow row } button
            && IsAncestorOf(button) ? (row.Key, button.Tag) : null;
        IEnumerable<TaskItem> shown = origin?.Only is { } screen
            ? snapshot.Items.Where(i => hub.GetSourceMonitor(i.Key) == screen) : snapshot.Items;
        Synchronise(hub, TaskGroups.Arrange(shown), TaskWording.Names);
        Filtered.Visibility = _rows.Count == 0 && snapshot.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ScheduleAges();
        if (focus is not { } f)
        {
            return;
        }

        UpdateLayout(); // A moved row gets a new container, and a used action can disappear while focused.
        if (Keyboard.FocusedElement is not Button { DataContext: TaskRow, IsVisible: true })
        {
            Button? same = Find(List, b => b.IsVisible && b.DataContext is TaskRow r && r.Key == f.Key && b.Tag == f.Action);
            (same ?? Find(List, b => b.IsVisible && b.DataContext is TaskRow r && r.Key == f.Key))?.Focus();
        }
    }

    /// <summary>Edits rows in place so scrolling and unaffected rows stay put.</summary>
    private void Synchronise(TaskHub hub, IReadOnlyList<TaskItem> items, TaskWording wording)
    {
        var wanted = items.Select(i => i.Key).ToHashSet();
        for (int i = _rows.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(_rows[i].Key))
            {
                _rows.RemoveAt(i);
            }
        }

        for (int i = 0; i < items.Count; i++)
        {
            int existing = -1;
            for (int j = i; j < _rows.Count && existing < 0; j++)
            {
                existing = _rows[j].Key == items[i].Key ? j : -1;
            }

            if (existing < 0)
            {
                _rows.Insert(i, new TaskRow(items[i].Key));
            }
            else if (existing != i)
            {
                _rows.Move(existing, i);
            }

            TaskGroup group = TaskGroups.Of(items[i]);
            bool first = i == 0 || TaskGroups.Of(items[i - 1]) != group;
            _rows[i].Update(
                items[i], hub.Now, hub.CanOpen(items[i].Key), first && _card is null ? TaskGroups.Title(group) : string.Empty,
                unassigned: _origin is not null && hub.GetSourceMonitor(items[i].Key) is null, ShowsTimelines ? hub.Zone : null, wording);
        }
    }

    private void OnChoose(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    private void OnTest(object sender, RoutedEventArgs e) => TestRequested?.Invoke();

    private void OnIntegrations(object sender, RoutedEventArgs e) => IntegrationsRequested?.Invoke();

    private void OnPersonal(object sender, RoutedEventArgs e) => PersonalRequested?.Invoke();

    private void OnAction(object sender, RoutedEventArgs e)
    {
        if (_hub is not null && sender is Button { DataContext: TaskRow row, Tag: string action })
        {
            switch (action)
            {
                case "Open":
                    _hub.Open(row.Key);
                    break;
                case "Timeline":
                    row.Toggle(_hub.Now, _hub.Zone);
                    Grown?.Invoke();
                    break;
                case "Read":
                    _hub.MarkRead(row.Key);
                    break;
                case "Dismiss":
                    _hub.Dismiss(row.Key);
                    break;
            }
        }
    }

    private static Button? Find(DependencyObject parent, Predicate<Button> match)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if ((child is Button button && match(button) ? button : Find(child, match)) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}

/// <summary>Lets the list tell where tasks came from, and optionally keep only those from one display.</summary>
internal sealed record TaskOrigin(PixelRect? Only);

/// <summary>One line of a timeline.</summary>
internal sealed record StepRow(string Time, string Text, string Length)
{
    public string Name => Length.Length == 0 ? $"{Time} {Text}" : $"{Time} {Text}, {Length}";
}

internal sealed class TaskRow(TaskKey key) : INotifyPropertyChanged
{
    private const int MostSteps = 12;

    private (TaskItem Item, string Age, string Spent, bool CanOpen, string Header, bool Unassigned, TaskWording Wording)? _state;
    private bool _expanded;

    public event PropertyChangedEventHandler? PropertyChanged;

    public TaskKey Key { get; } = key;

    public bool Unread => _state?.Item.Unread == true;

    /// <summary>Group title, on the first row of each group only.</summary>
    public string Header { get; private set; } = string.Empty;

    public Visibility HeaderVisibility { get; private set; }

    /// <summary>The plain character behind the glyph, which assistive technology reads.</summary>
    public string Symbol { get; private set; } = string.Empty;

    public string Glyph { get; private set; } = string.Empty;

    public Tone Tone { get; private set; }

    /// <summary>What it is called in words. The row shows the symbol of the tool, and a name only where that says more.</summary>
    public string Subject { get; private set; } = string.Empty;

    public string ToolGlyph { get; private set; } = string.Empty;

    /// <summary>The project. Empty when the symbol says it all.</summary>
    public string Project { get; private set; } = string.Empty;

    public string Lead => Project.Length > 0 ? $"  {Project} · " : "  ";

    /// <summary>A light runs along the row while something works.</summary>
    public Visibility WorkVisibility => Show(_state is { Item: { State: TaskState.Running, Stale: false } });

    public FontWeight StateWeight => Project.Length > 0 ? FontWeights.Normal : FontWeights.SemiBold;

    /// <summary>The first of two lines, on a narrow row.</summary>
    public string Short => Project.Length > 0 ? Project : State;

    /// <summary>What it is doing or how it ended.</summary>
    public string State { get; private set; } = string.Empty;

    /// <summary>The quieter second line. Names the tool when there is nothing to act on.</summary>
    public string Note { get; private set; } = string.Empty;

    public Visibility NoteVisibility => Show(Note.Length > 0);

    /// <summary>The same with the state in front, for when it does not fit behind the project.</summary>
    public string LongNote => Project.Length > 0 ? Join(State, Note) : Note;

    public Visibility LongNoteVisibility => Show(LongNote.Length > 0);

    public string Age { get; private set; } = string.Empty;

    public string Text { get; private set; } = string.Empty;

    /// <summary>Everything besides <see cref="Text"/>, in one phrase.</summary>
    public string Detail { get; private set; } = string.Empty;

    public string Name => $"{Text}, {Detail}";

    public string OpenName => $"Open source of {Text}";

    public string ReadName => $"Mark {Text} as read";

    public string DismissName => $"Dismiss {Text}";

    public Visibility OpenVisibility { get; private set; }

    public Visibility ReadVisibility { get; private set; }

    public Visibility DismissVisibility { get; private set; }

    public Visibility TimelineVisibility { get; private set; } = Visibility.Collapsed;

    public string TimelineGlyph => _expanded ? "\uE70E" : "\uE70D";

    public string TimelineName => $"{(_expanded ? "Hide" : "Show")} timeline of {Text}";

    public Visibility StepsVisibility => Show(_expanded);

    public IReadOnlyList<StepRow> Steps { get; private set; } = [];

    public IReadOnlyList<TaskSpan> Spans { get; private set; } = [];

    public void Toggle(DateTimeOffset now, TimeZoneInfo zone)
    {
        _expanded = !_expanded;
        ShowSteps(now, zone);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    private void ShowSteps(DateTimeOffset now, TimeZoneInfo zone)
    {
        Spans = _expanded && _state is { } state ? TaskTimeline.Spans(state.Item, now) : [];
        int left = Math.Max(0, Spans.Count - MostSteps);
        Steps =
        [
            .. left == 0 ? [] : new[] { new StepRow("Earlier", left == 1 ? "1 more step" : $"{left} more steps", string.Empty) },
            .. Spans.Skip(left).Select((s, i) => new StepRow(
                TimeText.Clock(s.From, zone),
                left + i == Spans.Count - 1 || s.State != TaskState.Running ? Word(s) : "Worked",
                s.Length is { } length ? TaskTimeline.Length(length) : string.Empty)),
        ];

        // The one that goes on is not over yet, so it keeps the words of the row.
        string Word(TaskSpan span) => span == Spans[^1] && _state!.Value.Item.IsActive
            ? TaskText.Describe(_state.Value.Item) : TaskTimeline.Describe(_state!.Value.Item, span.State);
    }

    /// <summary>Pass the time zone where the row can open its timeline.</summary>
    public void Update(
        TaskItem item, DateTimeOffset now, bool canOpen, string header, bool unassigned, TimeZoneInfo? zone = null,
        TaskWording wording = TaskWording.Names)
    {
        string age = TaskText.Age(now - item.UpdatedAt), spent = TaskTimeline.Spent(item, now);
        if (_state == (item, age, spent, canOpen, header, unassigned, wording))
        {
            return;
        }

        _state = (item, age, spent, canOpen, header, unassigned, wording);
        TimelineVisibility = Show(zone is not null && item.Steps.Count > 1);
        _expanded &= TimelineVisibility == Visibility.Visible;
        Header = header;
        HeaderVisibility = Show(header.Length > 0);
        Symbol = TaskText.Symbol(item);
        Text = TaskText.Detailed(item, wording);
        (Glyph, Tone) = StatusMark.For(item);
        Subject = TaskText.Subject(item, wording);
        ToolGlyph = StatusMark.ToolOf(item);
        Project = wording == TaskWording.Names && item.Key.Source is not (TaskSource.ClaudeCode or TaskSource.Codex) ? item.Project : string.Empty;
        State = TaskText.Describe(item);
        Age = age;
        // A waiting task already names its tool.
        string review = !canOpen && item is { State: TaskState.Failed, Unread: true } ? "Review in original tool" : string.Empty;
        string origin = unassigned ? "Unassigned" : string.Empty;
        Detail = Join(item.Unread ? $"Unread, {age}" : age, origin, review, spent);
        Note = Join(item.Unread ? "Unread" : string.Empty, origin, review);
        if (Note.Length == 0)
        {
            Note = item.Key.Source switch
            {
                TaskSource.ClaudeCode or TaskSource.Codex => string.Empty, TaskSource.BuildCli => "Island command", _ => "Test event",
            };
        }

        if (spent.Length > 0 && review.Length == 0)
        {
            Note = Join(Note, spent);
        }

        if (_expanded)
        {
            ShowSteps(now, zone!);
        }

        OpenVisibility = Show(canOpen);
        ReadVisibility = Show(item.Unread);
        DismissVisibility = Show(!item.IsActive || item.Stale);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    private static string Join(params string[] parts) => string.Join(" · ", parts.Where(p => p.Length > 0));

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
