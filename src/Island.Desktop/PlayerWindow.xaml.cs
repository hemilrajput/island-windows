using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Island.Core.Geometry;
using Island.Core.Media;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>
/// Websites on the card. Music has one window, and the sites the user chose have another. The card is transparent and
/// cannot hold a web page itself, so this window lies exactly on its page and comes and goes with it. Closing only hides
/// it, so the music goes on. Without a card, as with the task strip, it is an ordinary window next to the island.
/// </summary>
internal partial class PlayerWindow : Window
{
    /// <summary>How long a hidden player stays in memory without making a sound.</summary>
    internal static readonly TimeSpan Patience = TimeSpan.FromMinutes(15);

    private readonly Func<IPlayerBrowser> _create;
    private readonly DispatcherTimer _quiet = new() { Interval = Patience };
    private IPlayerBrowser? _browser;
    private PlayerSite? _site;
    private bool _closing;

    public PlayerWindow(Func<IPlayerBrowser> create)
    {
        _create = create;
        InitializeComponent();
        _quiet.Tick += (_, _) => Release();
        Offer(PlayerSite.All);
    }

    /// <summary>Puts these sites in the bar. An open one that is no longer among them ends.</summary>
    public void Offer(IReadOnlyList<PlayerSite> sites)
    {
        if (_site is { } open && !sites.Contains(open))
        {
            Conceal();
            Release();
        }

        bool music = sites.All(s => s.Kind is not null);
        Title = music ? "Island music" : "Island websites";
        CloseButton.ToolTip = music ? "Close. Music keeps playing" : "Close";
        AutomationProperties.SetName(CloseButton, (string)CloseButton.ToolTip);
        Sites.Children.Clear();
        foreach (PlayerSite site in sites)
        {
            var tab = new Button { Tag = site, Margin = new Thickness(0, 0, 4, 0), ToolTip = music ? null : site.Name };
            tab.Content = new TextBlock { Text = site.Name, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 100 };
            AutomationProperties.SetName(tab, site.Name);
            tab.Click += (_, _) => SiteRequested?.Invoke(site);
            Sites.Children.Add(tab);
        }

        Mark();
    }

    /// <summary>Another site was chosen. It can need another size, which the owner decides.</summary>
    public event Action<PlayerSite>? SiteRequested;

    /// <summary>Someone or something is about to take the window away.</summary>
    public event Action? Concealing;

    public nint Handle => new WindowInteropHelper(this).Handle;

    /// <summary>Tests leave the keyboard where it is.</summary>
    internal bool TakesFocus { get; init; } = true;

    /// <summary>The player is loaded, whether or not anyone can see it.</summary>
    internal bool IsLoadedInMemory => _browser is not null;

    internal bool IsWaitingToRelease => _quiet.IsEnabled;

    /// <summary>
    /// Shows the window. The same player goes on as it was; another one replaces it. On a card it stays above it and
    /// takes the keyboard only when someone clicks into it.
    /// </summary>
    public void Open(PlayerSite site, PixelRect bounds, Window? card = null)
    {
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        if (Owner != card)
        {
            Owner = card;
            Topmost = card is not null;
        }

        MoveTo(bounds);
        _quiet.Stop();
        ShowActivated = TakesFocus && card is null;
        if (!IsVisible)
        {
            Show();
        }

        if (TakesFocus && card is null)
        {
            Activate(); // Someone asked for it, and wants to type or choose.
        }

        if (_browser is null || _site != site)
        {
            Load(site);
        }
        else
        {
            _browser.Rest(false);
            if (IsActive)
            {
                _browser.View.Focus();
            }
        }
    }

    /// <summary>Whether someone can see this site now, or why it could not open.</summary>
    public bool IsShowing(PlayerSite site) => IsVisible && _site == site;

    public void MoveTo(PixelRect bounds)
    {
        if (OverlayWindow.GetBounds(Handle) != bounds)
        {
            OverlayWindow.Move(Handle, bounds);
            OverlayWindow.Move(Handle, bounds); // Undo any resize suggested while crossing DPI boundaries.
        }
    }

    /// <summary>Follows the island when that is black in every theme.</summary>
    public void SetBlack(bool black) => Theme.SetBlack(this, black);

    /// <summary>The ad blocker was switched on or off, or is here now.</summary>
    public void Refit() => _browser?.RefitAsync();

    /// <summary>Ends the player and what it plays.</summary>
    public void Release()
    {
        _quiet.Stop();
        if (_browser is { } browser)
        {
            _browser = null;
            _site = null;
            Page.Children.Remove(browser.View);
            browser.Dispose();
        }
    }

    /// <summary>Closes for good. Closing in any other way only hides the window.</summary>
    public void End()
    {
        _closing = true;
        Release();
        Close();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        OverlayWindow.RoundCorners(new WindowInteropHelper(this).Handle);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!_closing)
        {
            e.Cancel = true;
            Conceal();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && Header.IsKeyboardFocusWithin) // A page uses Escape itself.
        {
            e.Handled = true;
            Conceal();
        }
    }

    /// <summary>Takes the window away and leaves the music on.</summary>
    public void Conceal()
    {
        if (IsVisible)
        {
            Concealing?.Invoke();
            Hide();
            Owner = null; // The card may close for good, and would take the music with it.
            _browser?.Rest(true);
            WaitForQuiet();
        }
    }

    private async void Load(PlayerSite site)
    {
        _site = site;
        Mark();
        HostText.Text = string.Empty;
        Say($"Opening {site.Name}…");
        IPlayerBrowser browser = _browser ?? Create();
        browser.View.Visibility = Visibility.Hidden; // The words show until the page has something.
        try
        {
            await browser.OpenAsync(site);
        }
        catch (Exception) // The engine is missing, broken or blocked by a policy, and each fails in its own way.
        {
            if (_browser == browser)
            {
                Fail($"{site.Name} could not open. Island needs Microsoft Edge WebView2, which is part of Windows 11.");
            }
        }
    }

    private void Mark()
    {
        foreach (Button tab in Sites.Children)
        {
            bool open = Equals(tab.Tag, _site);
            tab.SetResourceReference(StyleProperty, open ? "Island.SmallButton" : "Island.SmallQuietButton");
            AutomationProperties.SetItemStatus(tab, open ? "Selected" : string.Empty);
        }
    }

    private IPlayerBrowser Create()
    {
        IPlayerBrowser browser = _browser = _create();
        browser.PlayingChanged += WaitForQuiet;
        browser.Moved += address => HostText.Text = _site?.Elsewhere(address) ?? string.Empty;
        browser.Shown += () =>
        {
            if (_browser == browser && browser.View.Visibility != Visibility.Visible)
            {
                browser.View.Visibility = Visibility.Visible;
                MessagePanel.Visibility = Visibility.Collapsed;
                if (IsActive)
                {
                    browser.View.Focus();
                }
            }
        };
        browser.Failed += () =>
        {
            if (_browser == browser)
            {
                Fail(_site?.Kind is null ? "The website stopped." : "The player stopped.");
            }
        };
        Page.Children.Add(browser.View);
        return browser;
    }

    private void Fail(string message)
    {
        PlayerSite? site = _site;
        Release();
        _site = site; // For another try.
        Say(message);
        RetryButton.Visibility = Visibility.Visible;
    }

    private void Say(string message)
    {
        Message.Text = message;
        MessagePanel.Visibility = Visibility.Visible;
        RetryButton.Visibility = Visibility.Collapsed;
    }

    /// <summary>A hidden player that makes no sound for a while gives its memory back.</summary>
    private void WaitForQuiet()
    {
        _quiet.Stop();
        if (!IsVisible && _browser is { IsPlaying: false })
        {
            _quiet.Start();
        }
    }

    private void OnHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && Owner is null)
        {
            DragMove();
        }
    }

    private void OnBack(object sender, RoutedEventArgs e) => _browser?.Back();

    private void OnReload(object sender, RoutedEventArgs e) => _browser?.Reload();

    private void OnClose(object sender, RoutedEventArgs e) => Conceal();

    private void OnRetry(object sender, RoutedEventArgs e)
    {
        if (_site is { } site)
        {
            Load(site);
        }
    }
}
