using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Island.Core.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Island.Desktop;

/// <summary>Shows one website at a time. Everything happens on the dispatcher.</summary>
internal interface IPlayerBrowser : IDisposable
{
    UIElement View { get; }

    /// <summary>Whether the page makes sound now.</summary>
    bool IsPlaying { get; }

    event Action? PlayingChanged;

    /// <summary>The page is somewhere else now.</summary>
    event Action<Uri>? Moved;

    /// <summary>The page has something to show.</summary>
    event Action? Shown;

    /// <summary>The browser stopped working. It is of no use after this.</summary>
    event Action? Failed;

    /// <summary>Goes to the site's first page. Throws when Windows has no browser for it.</summary>
    Task OpenAsync(PlayerSite site);

    void Back();

    void Reload();

    /// <summary>Uses less memory while nobody can see it. Music goes on.</summary>
    void Rest(bool resting);
}

/// <summary>
/// Microsoft Edge's engine, with its own cookies in Island's folder. The pages cannot use the microphone, camera, files
/// or other apps, and Island neither reads nor changes them.
/// </summary>
internal sealed class PlayerBrowser(string folder) : IPlayerBrowser
{
    private readonly WebView2 _view = new() { DefaultBackgroundColor = System.Drawing.Color.Black };
    private PlayerSite? _site;
    private bool _disposed;

    public UIElement View => _view;

    public bool IsPlaying => !_disposed && _view.CoreWebView2?.IsDocumentPlayingAudio == true;

    public event Action? PlayingChanged;

    public event Action<Uri>? Moved;

    public event Action? Shown;

    public event Action? Failed;

    public async Task OpenAsync(PlayerSite site)
    {
        _site = site;
        if (_view.CoreWebView2 is null)
        {
            CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(
                null, folder, new CoreWebView2EnvironmentOptions
                {
                    IsCustomCrashReportingEnabled = true, // Crash reports are not sent.
                    ScrollBarStyle = CoreWebView2ScrollbarStyle.FluentOverlay, // Thin ones, because the window is small.
                });
            if (_disposed)
            {
                return;
            }

            await _view.EnsureCoreWebView2Async(environment);
            if (_disposed)
            {
                return;
            }

            SetUp(_view.CoreWebView2!);
        }

        if (_site == site) // Another one may have been chosen meanwhile.
        {
            _view.ZoomFactor = site.Zoom;
            _view.CoreWebView2!.Navigate(site.Home.AbsoluteUri);
        }
    }

    public void Back()
    {
        if (!_disposed && _view.CoreWebView2 is { CanGoBack: true } core)
        {
            core.GoBack();
        }
    }

    public void Reload()
    {
        if (!_disposed)
        {
            _view.CoreWebView2?.Reload();
        }
    }

    public void Rest(bool resting)
    {
        if (!_disposed && _view.CoreWebView2 is { } core)
        {
            core.MemoryUsageTargetLevel = resting ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            (_view.Parent as Panel)?.Children.Remove(_view);
            _view.Dispose();
        }
    }

    private void SetUp(CoreWebView2 core)
    {
        CoreWebView2Settings settings = core.Settings;
        settings.AreDevToolsEnabled = settings.AreHostObjectsAllowed = settings.IsWebMessageEnabled = false;
        settings.IsPasswordAutosaveEnabled = settings.IsGeneralAutofillEnabled = false;
        settings.IsStatusBarEnabled = settings.AreBrowserAcceleratorKeysEnabled = false;
        core.NavigationStarting += (_, e) => e.Cancel = !PlayerSite.MayOpen(Read(e.Uri));
        core.PermissionRequested += (_, e) =>
        {
            // The next song may start by itself. Everything else a page can ask for is refused.
            e.State = e.PermissionKind == CoreWebView2PermissionKind.Autoplay
                ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            e.Handled = true;
        };
        core.DownloadStarting += (_, e) => e.Cancel = e.Handled = true;
        core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
        core.NewWindowRequested += OnNewWindow;
        core.SourceChanged += (_, _) =>
        {
            if (Read(core.Source) is { } address)
            {
                Moved?.Invoke(address);
            }
        };
        core.ContentLoading += (_, _) => Shown?.Invoke();
        core.IsDocumentPlayingAudioChanged += (_, _) => PlayingChanged?.Invoke();
        core.ProcessFailed += (_, e) =>
        {
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited
                or CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
            {
                // Not from inside the event, because the answer to it is to dispose of the browser.
                _view.Dispatcher.BeginInvoke(() =>
                {
                    if (!_disposed)
                    {
                        Failed?.Invoke();
                    }
                });
            }
        };
    }

    private void OnNewWindow(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (!e.IsUserInitiated || Read(e.Uri) is not { } address || !PlayerSite.MayOpen(address))
        {
            return;
        }

        if (_site?.Owns(address) == true)
        {
            _view.CoreWebView2!.Navigate(address.AbsoluteUri);
            return;
        }

        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Win32Exception) // No browser is set up. The player stays as it is.
        {
        }
    }

    private static Uri? Read(string address) => Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) ? uri : null;
}
