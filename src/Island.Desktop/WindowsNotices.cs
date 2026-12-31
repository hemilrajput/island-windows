using System.IO;
using System.Runtime.InteropServices;
using Island.Core.Alerts;
using Windows.ApplicationModel;
using Windows.Storage.Streams;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Island.Desktop;

/// <summary>
/// Reads the notifications Windows keeps. It announces new ones only to packaged apps, so a change of its file is the
/// sign to look. The file itself is never opened, and nothing is dismissed or marked.
/// </summary>
internal sealed class WindowsNotices : INoticeSource
{
    private const uint LargestLogo = 256 * 1024;

    private readonly UserNotificationListener _listener;
    private readonly FileSystemWatcher _file;

    private WindowsNotices(UserNotificationListener listener)
    {
        _listener = listener;
        _file = new FileSystemWatcher(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Notifications"),
            "wpndatabase.db*")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size,
        };
        _file.Changed += (_, _) => Touched?.Invoke();
        _file.Error += (_, _) => Touched?.Invoke(); // Too many at once to tell them apart.
        _file.EnableRaisingEvents = true;
    }

    public event Action? Touched;

    /// <summary>Null when the user or a policy keeps notifications from apps.</summary>
    public static async Task<INoticeSource?> OpenAsync()
    {
        UserNotificationListener listener = UserNotificationListener.Current;
        try
        {
            return await listener.RequestAccessAsync() == UserNotificationListenerAccessStatus.Allowed ? new WindowsNotices(listener) : null;
        }
        catch (ArgumentException)
        {
            return null; // Its folder is not there.
        }
    }

    public async Task<IReadOnlyList<uint>> ReadNumbersAsync() =>
        [.. (await _listener.GetNotificationsAsync(NotificationKinds.Toast)).Select(n => n.Id)];

    public async Task<AppNotice?> ReadAsync(uint number)
    {
        if (_listener.GetNotification(number) is not { } found)
        {
            return null;
        }

        string? name = null, id = null;
        byte[]? logo = null;
        try
        {
            AppInfo app = found.AppInfo;
            name = app.DisplayInfo.DisplayName;
            id = app.AppUserModelId;
            logo = await ReadLogoAsync(app);
        }
        catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException or InvalidCastException or ArgumentException or NullReferenceException)
        {
            // An app that was removed, or one that never said who it is.
        }

        IEnumerable<string?> lines = [];
        try
        {
            lines = found.Notification.Visual.Bindings.FirstOrDefault()?.GetTextElements().Select(t => t.Text).ToArray() ?? lines;
        }
        catch (COMException)
        {
        }

        return AppNotice.Create(name, id, lines, logo);
    }

    public void Dispose() => _file.Dispose();

    private static async Task<byte[]?> ReadLogoAsync(AppInfo app)
    {
        if (app.DisplayInfo.GetLogo(new global::Windows.Foundation.Size(64, 64)) is not { } reference)
        {
            return null;
        }

        using IRandomAccessStreamWithContentType stream = await reference.OpenReadAsync();
        if (stream.Size is 0 or > LargestLogo)
        {
            return null;
        }

        using var reader = new DataReader(stream);
        await reader.LoadAsync((uint)stream.Size);
        byte[] bytes = new byte[reader.UnconsumedBufferLength];
        reader.ReadBytes(bytes);
        return bytes;
    }
}
