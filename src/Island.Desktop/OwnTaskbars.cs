using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Core.Taskbar;
using Island.Windows.Shell;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>What the bars need from Windows. Replaced in tests, so those never start or move a real app.</summary>
internal sealed record BarSources(
    Func<IReadOnlyList<BarWindowInfo>> Windows, Func<BarApp, AppFace> Face, Action<BarApp> Start,
    Action<long> Activate, Action<long> Minimize, Action<long> Close, Action<IReadOnlyList<PixelRect>> Cover)
{
    /// <param name="cover">Gets the places of the bars that are shown.</param>
    public static BarSources Real(Action<IReadOnlyList<PixelRect>> cover)
    {
        var windows = new AppWindows();
        return new BarSources(windows.Read, ReadFace, app => ShellApps.Start(app.AppId, app.Path), AppWindows.Activate, AppWindows.Minimize, AppWindows.Close, cover);
    }

    private static AppFace ReadFace(BarApp app)
    {
        (string? id, string? path) = (app.AppId, app.Path);
        string? known = id is null ? null : ShellApps.Describe(id).Name;
        string name = known ?? System.IO.Path.GetFileNameWithoutExtension(path) ?? id ?? "App";
        // An app inside a browser has the program of the browser, and only its window knows its own picture.
        if (id is not null && known is null && app.IsRunning && AppWindows.Icon(app.Windows[0].Window) is not 0 and var icon && FromIcon(icon) is { } own)
        {
            return own with { Name = name };
        }

        // The large one is drawn with the most care. An old app has only a small one, which Windows leaves small.
        if (ShellApps.ReadPicture(id, path, 256) is not { } picture
            || (PictureScale.Filled(picture.Pixels, picture.Width, picture.Height) < 0.5 && (picture = ShellApps.ReadPicture(id, path, 48)) is null))
        {
            return new AppFace(name, AppFace.Unknown, Color.FromRgb(0xC6, 0xCB, 0xD0));
        }

        (byte[] pixels, int width, int height) = PictureScale.Reduce(picture.Pixels, picture.Width, picture.Height, AppFace.Side);
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        image.Freeze();
        return new AppFace(name, image, AppFace.ColourOf(pixels, width, height));
    }

    private static AppFace? FromIcon(nint icon)
    {
        try
        {
            var image = new FormatConvertedBitmap(
                System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), PixelFormats.Pbgra32, null, 0);
            image.Freeze();
            var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(pixels, image.PixelWidth * 4, 0);
            return new AppFace(string.Empty, image, AppFace.ColourOf(pixels, image.PixelWidth, image.PixelHeight));
        }
        catch (Exception error) when (error is COMException or ArgumentException or Win32Exception)
        {
            return null; // The window closed and took its picture along.
        }
    }
}

/// <summary>
/// Island's taskbar on every display that has one of Windows. Each bar lies on top, and <see cref="TaskbarCover"/> makes the
/// original below see-through meanwhile. Dispatcher-owned.
/// </summary>
internal sealed class OwnTaskbars : IDisposable
{
    public static readonly TimeSpan Peek = TimeSpan.FromSeconds(30);

    private readonly PcHub _pc;
    private readonly TimeProvider _clock;
    private readonly BarSources _sources;
    private readonly Dictionary<SurfaceId, BarWindow> _bars = [];
    private readonly Dictionary<string, AppFace> _faces = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _asked = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _hover = new() { Interval = TimeSpan.FromMilliseconds(380) }, _peek = new() { Interval = Peek };
    private IReadOnlyList<Surface> _screens = [];
    private IReadOnlySet<SurfaceId> _occupied = new HashSet<SurfaceId>();
    private IslandSettings _settings = IslandSettings.Default;
    private TaskbarReading? _windows; // What Windows has on its own taskbars.
    private IReadOnlyList<BarApp> _apps = [];
    private BarFlyout? _flyout;
    private (BarWindow Bar, AppButton Button)? _over;
    private bool _visible, _redacted, _disposed;

    public OwnTaskbars(PcHub pc, TimeProvider clock, BarSources sources)
    {
        (_pc, _clock, _sources) = (pc, clock, sources);
        _pc.Changed += ShowStatus;
        _hover.Tick += (_, _) => OnHover();
        _peek.Tick += (_, _) =>
        {
            _peek.Stop();
            Reconcile();
        };
    }

    public event Action? SettingsRequested;

    /// <summary>The block with the network and the battery was clicked on this display.</summary>
    public event Action<SurfaceId>? ControlsRequested;

    public event Action? PanelOpening;

    /// <summary>A bar came, went or changed its parts, so the free places are others.</summary>
    public event Action? Changed;

    public IReadOnlyList<nint> Handles => [.. _bars.Values.Where(b => b.IsVisible).Select(b => b.Handle)];

    internal IReadOnlyCollection<BarWindow> Bars => _bars.Values;

    internal BarFlyout? Flyout => _flyout;

    public void Apply(Topology topology, IslandSettings settings)
    {
        (_screens, _settings) = (topology.Screens, settings);
        foreach (BarWindow bar in _bars.Values)
        {
            Dress(bar);
        }

        Reconcile();
    }

    public void SetReading(TaskbarReading reading)
    {
        _windows = reading;
        Reconcile();
    }

    public void SetVisible(bool visible, IReadOnlySet<SurfaceId> occupied)
    {
        (_visible, _occupied) = (visible, occupied);
        Reconcile();
    }

    /// <summary>Windows may be about to mirror, so titles and pictures go at once.</summary>
    public void SetRedacted(bool redacted)
    {
        _redacted = redacted;
        if (redacted)
        {
            _flyout?.Leave();
        }
    }

    /// <summary>A window opened, closed or came to the front.</summary>
    public void Refresh()
    {
        if (_bars.Count == 0)
        {
            return;
        }

        IReadOnlyList<BarApp> apps = BarApps.Merge(_windows?.Apps ?? [], _sources.Windows());
        if (apps.Count == _apps.Count && apps.Zip(_apps).All(p => p.First.SameAs(p.Second)))
        {
            return;
        }

        _apps = apps;
        ShowApps();
    }

    /// <summary>What is free on each display: around Island's own bar where there is one, else around the buttons of Windows.</summary>
    public TaskbarLayout Layout(TaskbarLayout windows)
    {
        BarWindow[] shown = [.. _bars.Values.Where(b => b.IsVisible)];
        PixelRect[] covered = [.. shown.Select(b => OverlayWindow.GetBounds(b.Handle)).OfType<PixelRect>()];
        return windows with
        {
            Taken = [.. windows.Taken.Where(t => !covered.Any(c => t.Left < c.Right && t.Right > c.Left && t.Top < c.Bottom && t.Bottom > c.Top)), .. shown.SelectMany(TakenOn)],
            Own = covered,
        };
    }

    /// <summary>Everything up to the last app counts as taken, so the island sits beside the clock and not at the far end.</summary>
    private static IEnumerable<PixelRect> TakenOn(BarWindow bar) => bar.Taken.Select((part, i) => i == 0 ? part with { Left = OverlayWindow.GetBounds(bar.Handle)?.Left ?? part.Left } : part);

    public void KeepAbove(IReadOnlyList<nint> bars)
    {
        foreach ((SurfaceId id, BarWindow bar) in _bars.ToArray())
        {
            Guard(id, () => OverlayWindow.KeepAbove(bar.Handle, bars));
        }

        Cover();
    }

    /// <summary>Windows puts its taskbar in front while Start or a panel is open, so it must not be seen then.</summary>
    private void Cover() => _sources.Cover([.. _bars.Values.Where(b => b.IsVisible).Select(b => OverlayWindow.GetBounds(b.Handle)).OfType<PixelRect>()]);

    public void Dispose()
    {
        _disposed = true;
        _hover.Stop();
        _peek.Stop();
        _pc.Changed -= ShowStatus;
        foreach (SurfaceId id in _bars.Keys.ToArray())
        {
            Drop(id);
        }

        _flyout?.Close();
    }

    private bool IsWanted => _settings.OwnTaskbar && _visible && !_peek.IsEnabled && _windows is not null;

    private void Reconcile()
    {
        if (_disposed)
        {
            return;
        }

        (Surface Screen, PixelRect Strip)[] wanted = IsWanted
            ? [.. _screens.Where(s => !_occupied.Contains(s.Id)).Select(s => (s, Strip: TaskbarPolicy.FindStrip(s, _windows!.Layout))).Where(p => p.Strip is not null).Select(p => (p.s, p.Strip!.Value))]
            : [];
        bool changed = false;
        foreach (SurfaceId gone in _bars.Keys.Except(wanted.Select(w => w.Screen.Id)).ToArray())
        {
            Drop(gone);
            changed = true;
        }

        foreach ((Surface screen, PixelRect strip) in wanted)
        {
            Guard(screen.Id, () =>
            {
                bool created = !_bars.TryGetValue(screen.Id, out BarWindow? bar);
                if (bar is null)
                {
                    bar = Create();
                    _bars.Add(screen.Id, bar);
                }

                bar.Place(strip);
                if (created)
                {
                    bar.Show(_apps, FaceOf);
                    bar.Show(_pc.Status, HasHiddenIcons(screen));
                    bar.Show();
                    bar.Place(strip); // Correct anything the framework adjusted while showing.
                    OverlayWindow.PutOnTop(bar.Handle);
                    changed = true;
                }
            });
        }

        if (_bars.Count == 0)
        {
            _hover.Stop();
            _flyout?.Leave();
            _apps = [];
        }
        else
        {
            Refresh();
        }

        if (changed)
        {
            Cover();
            Changed?.Invoke();
        }
    }

    private BarWindow Create()
    {
        var bar = new BarWindow(_clock);
        Dress(bar);
        bar.AppClicked += OnClick;
        bar.AnotherRequested += button => _sources.Start(button.App);
        bar.AppEntered += (b, button) =>
        {
            _over = (b, button);
            Wait(_flyout is { IsVisible: true, HasActions: false } ? 60 : 380); // From one app to the next without a pause.
        };
        bar.AppLeft += () =>
        {
            _over = null;
            Wait(260);
        };
        bar.AppMenuRequested += (b, button) => Open(b, button, button.App, menu: true);
        bar.MenuRequested += OpenMenu;
        bar.PanelOpening += () => PanelOpening?.Invoke();
        bar.ControlsRequested += b =>
        {
            _flyout?.Leave();
            ControlsRequested?.Invoke(_bars.First(p => p.Value == b).Key);
        };
        bar.HiddenIconsRequested += () => _ = TaskbarReader.OpenHiddenIconsAsync();
        return bar;
    }

    private void Dress(System.Windows.FrameworkElement window)
    {
        Theme.SetBlack(window, _settings.Surface == IslandSurface.Black);
        Motions.SetAreAllowed(window, _settings.Motion == MotionMode.System);
    }

    private bool HasHiddenIcons(Surface screen) => screen.Primary && _windows?.HasHiddenIcons == true;

    private void ShowStatus()
    {
        foreach ((SurfaceId id, BarWindow bar) in _bars.ToArray())
        {
            if (_screens.FirstOrDefault(s => s.Id == id) is { } screen)
            {
                Guard(id, () => bar.Show(_pc.Status, HasHiddenIcons(screen)));
            }
        }
    }

    private void ShowApps()
    {
        foreach ((SurfaceId id, BarWindow bar) in _bars.ToArray())
        {
            Guard(id, () => bar.Show(_apps, FaceOf));
        }

        if (_flyout is { IsVisible: true, Key: { } key } && _apps.FirstOrDefault(a => a.Key == key) is var app
            && (app is null || (app.Windows.Count == 0 && !_flyout.HasActions)))
        {
            _flyout.Leave();
        }

        Changed?.Invoke();
    }

    /// <summary>Name and picture come from the disk, so a plain button waits for them.</summary>
    private AppFace FaceOf(BarApp app)
    {
        string key = $"{app.Key}|{app.Path}"; // The program of some apps is only known once they run.
        if (_faces.TryGetValue(key, out AppFace? face))
        {
            return face;
        }

        if (_asked.Add(key))
        {
            _ = ReadAsync();
        }

        return new AppFace("App", null, Color.FromRgb(0xC6, 0xCB, 0xD0));

        async Task ReadAsync()
        {
            AppFace read = await Task.Run(() => _sources.Face(app));
            if (!_disposed)
            {
                _faces[key] = read;
                ShowApps();
            }
        }
    }

    private void OnClick(BarWindow bar, AppButton button)
    {
        BarApp app = button.App;
        _hover.Stop();
        if (app.Windows.Count > 1)
        {
            Open(bar, button, app, menu: false);
            return;
        }

        _flyout?.Leave();
        if (app.Windows.Count == 0)
        {
            _sources.Start(app);
        }
        else if (app.WouldMinimize)
        {
            _sources.Minimize(app.Windows[0].Window);
        }
        else
        {
            _sources.Activate(app.Windows[0].Window);
        }
    }

    private void Wait(int milliseconds)
    {
        _hover.Stop();
        _hover.Interval = TimeSpan.FromMilliseconds(milliseconds);
        _hover.Start();
    }

    private void OnHover()
    {
        _hover.Stop();
        if (_over is var (bar, button) && button.IsMouseOver)
        {
            if (_flyout is { IsVisible: true } open && open.Key == button.App.Key)
            {
                return;
            }

            if (button.App.IsRunning)
            {
                Open(bar, button, button.App, menu: false);
            }
            else
            {
                _flyout?.Leave();
            }
        }
        else if (_flyout is { IsVisible: true, IsMouseOver: false })
        {
            _flyout.Leave();
        }
    }

    private void Open(BarWindow bar, AppButton button, BarApp app, bool menu)
    {
        List<(string, string, Action)> actions = [];
        if (menu)
        {
            actions.Add(("\uE8A7", app.IsRunning ? "New window" : "Open", () => Then(() => _sources.Start(app))));
            if (app.IsRunning)
            {
                actions.Add(("\uE711", app.Windows.Count == 1 ? "Close window" : "Close all windows", () => Then(() =>
                {
                    foreach (BarWindowInfo window in app.Windows)
                    {
                        _sources.Close(window.Window);
                    }
                })));
            }
        }

        Show(bar, button, app, actions);
    }

    private void OpenMenu(BarWindow bar) => Show(bar, null, null,
    [
        ("\uE9D9", "Task Manager", () => Then(() => ShellApps.Start(null, "taskmgr.exe"))),
        ("\uE713", "Island settings", () => Then(() => SettingsRequested?.Invoke())),
        ("\uE7C4", "Windows taskbar for 30 s", () => Then(ShowWindowsTaskbar)),
    ]);

    /// <summary>For what Island's bar does not have, such as pinning an app.</summary>
    internal void ShowWindowsTaskbar()
    {
        _peek.Start();
        Reconcile();
    }

    private void Then(Action act)
    {
        _flyout?.Leave();
        act();
    }

    private void Show(BarWindow bar, AppButton? button, BarApp? app, IReadOnlyList<(string, string, Action)> actions)
    {
        SurfaceId id = _bars.FirstOrDefault(b => b.Value == bar).Key;
        if (_screens.FirstOrDefault(s => s.Id == id) is not { } screen)
        {
            return;
        }

        if (_flyout is null)
        {
            _flyout = new BarFlyout();
            _flyout.WindowChosen += window => Then(() => _sources.Activate(window));
            _flyout.CloseRequested += window => Then(() => _sources.Close(window));
            _flyout.MouseLeave += (_, _) => Wait(260);
            _flyout.MouseEnter += (_, _) => _hover.Stop();
        }

        Dress(_flyout);
        bool details = !_redacted && DisplayPolicy.Resolve(screen, _settings).Reason == PrivacyReason.None;
        _flyout.Fill(app, app is null ? null : FaceOf(app), details, actions);
        double middle = button is not null ? bar.MiddleOf(button) : bar.PointToScreen(System.Windows.Input.Mouse.GetPosition(bar)).X;
        Guard(id, () => _flyout.Open(screen.Work, screen.Dpi, middle));
    }

    /// <summary>A bar that failed goes, and the original of Windows is there again.</summary>
    private void Guard(SurfaceId id, Action action)
    {
        try
        {
            action();
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception or COMException)
        {
            Drop(id);
        }
    }

    private void Drop(SurfaceId id)
    {
        if (_bars.Remove(id, out BarWindow? bar))
        {
            if (_over?.Bar == bar)
            {
                _over = null;
            }

            bar.Close();
        }
    }
}
