using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Island.Core.Clips;
using Island.Desktop;
using Island.Windows.Shell;

namespace Island.Windows.Tests;

/// <summary>Uses made-up content. The user's clipboard is never read or changed here.</summary>
public sealed class ClipboardTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("IslandTests-").FullName;
    private readonly Clock _clock = new();
    private ClipboardContent? _content;
    private int _reads;

    private string FilePath => Path.Combine(_folder, "clips.bin");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task Off_means_nothing_is_read()
    {
        using ClipboardHub hub = Hub();
        _content = new ClipboardContent(Text: "a");
        hub.OnCopied();
        Assert.False(hub.HasTimer);
        await hub.ReadAsync();
        Assert.Empty(hub.History.Items);
        hub.Apply(true);
        hub.OnCopied();
        Assert.True(hub.HasTimer);
        await hub.ReadAsync();
        Assert.Equal("a", Assert.Single(hub.History.Items).Text);
    }

    [Fact]
    public void Chosen_item_is_offered_the_way_other_apps_expect() => Run(() =>
    {
        DataObject? given = null;
        using var hub = new ClipboardHub(_clock, Dispatcher.CurrentDispatcher, new ProtectedFile(FilePath), () => _content, d => (given = d) is not null);
        hub.Apply(true);

        Give(new ClipboardContent(Text: " two\nlines "));
        Assert.Equal(" two\nlines ", given!.GetText());
        Give(new ClipboardContent(Files: [@"C:\made up\a.txt", @"C:\made up\b"]));
        Assert.Equal([@"C:\made up\a.txt", @"C:\made up\b"], given!.GetFileDropList().Cast<string>());
        Assert.False(given.GetDataPresent("Preferred DropEffect")); // Never a wish to move them.
        Give(new ClipboardContent(Png: Png(3, 2)));
        Assert.Equal(3, given!.GetImage().PixelWidth);
        Assert.IsType<MemoryStream>(given.GetData("PNG"));
        Assert.False(given.ContainsText()); // The size is only our label.

        given = null;
        Assert.False(hub.PutBack(Guid.NewGuid()));
        Assert.Null(given);

        void Give(ClipboardContent content)
        {
            _content = content;
            Task reading = hub.ReadAsync();
            while (!reading.IsCompleted)
            {
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            }

            Assert.True(hub.PutBack(hub.History.Items[0].Id));
        }
    });

    [Fact]
    public async Task Only_pins_reach_the_disk_and_come_back()
    {
        using (ClipboardHub hub = Hub(on: true))
        {
            await Copy(hub, "passing-words");
            Assert.False(File.Exists(FilePath));
            await Copy(hub, "snippet-words");
            hub.Pin(hub.History.Items[0].Id, true);
            string stored = Encoding.Latin1.GetString(File.ReadAllBytes(FilePath));
            Assert.DoesNotContain("words", stored);
        }

        using ClipboardHub again = Hub(on: true);
        Assert.Equal("snippet-words", Assert.Single(again.History.Items).Text);
        again.Remove(again.History.Items[0].Id);
        again.Apply(false);
        again.Apply(true);
        Assert.Empty(again.History.Items);
    }

    [Fact]
    public async Task Items_expire_without_a_new_copy_and_then_nothing_ticks()
    {
        using ClipboardHub hub = Hub(on: true);
        await Copy(hub, "a");
        _clock.Now += TimeSpan.FromHours(9);
        hub.Refresh();
        Assert.True(hub.HasTimer);
        Assert.Single(hub.History.Items);
        _clock.Now += TimeSpan.FromHours(2); // Asleep past the end.
        hub.Refresh();
        Assert.Empty(hub.History.Items);
        Assert.False(hub.HasTimer);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Slow_read_cannot_undo_clearing_or_turning_off(bool clear)
    {
        using var hold = new ManualResetEventSlim();
        using var hub = new ClipboardHub(_clock, Dispatcher.CurrentDispatcher, new ProtectedFile(FilePath), () =>
        {
            hold.Wait();
            return new ClipboardContent(Text: "late");
        });
        hub.Apply(true);
        Task read = hub.ReadAsync();
        if (clear)
        {
            hub.Clear();
        }
        else
        {
            hub.Apply(false);
        }

        hold.Set();
        await read;
        Assert.Empty(hub.History.Items);
    }

    [Theory]
    [InlineData(40, 32)]
    [InlineData(40, 24)]
    [InlineData(124, 32)]
    public async Task Copied_bitmap_becomes_a_picture_with_the_right_colours(int header, int bits)
    {
        using ClipboardHub hub = Hub(on: true);
        _content = new ClipboardContent(Bitmap: Bitmap(header, bits));
        await hub.ReadAsync();
        ClipItem item = Assert.Single(hub.History.Items);
        Assert.Equal((ClipKind.Picture, "3 × 2"), (item.Kind, item.Text));
        using var stream = new MemoryStream(item.Picture.ToArray());
        var frame = new FormatConvertedBitmap(BitmapDecoder.Create(stream, 0, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgr24, null, 0);
        byte[] pixels = new byte[3 * 3 * 2];
        frame.CopyPixels(pixels, 9, 0);
        Assert.Equal([10, 20, 200], pixels[..3]);
    }

    [Fact]
    public async Task Damaged_or_huge_pictures_are_ignored()
    {
        using ClipboardHub hub = Hub(on: true);
        byte[] cut = Bitmap(40, 32)[..44], odd = Bitmap(40, 32), huge = Bitmap(40, 32);
        odd[0] = 200;
        BitConverter.TryWriteBytes(huge.AsSpan(4), 60_000);
        BitConverter.TryWriteBytes(huge.AsSpan(8), 60_000);
        foreach (ClipboardContent content in new ClipboardContent[]
            { new(Bitmap: []), new(Bitmap: cut), new(Bitmap: odd), new(Bitmap: huge), new(Png: [1, 2, 3]), new() })
        {
            _content = content;
            await hub.ReadAsync();
        }

        Assert.Empty(hub.History.Items);
        Assert.Equal(6, _reads);
    }

    private static byte[] Bitmap(int header, int bits)
    {
        int stride = (3 * bits / 8 + 3) / 4 * 4;
        byte[] data = new byte[header + stride * 2];
        BitConverter.TryWriteBytes(data, header);
        BitConverter.TryWriteBytes(data.AsSpan(4), 3);
        BitConverter.TryWriteBytes(data.AsSpan(8), 2);
        BitConverter.TryWriteBytes(data.AsSpan(12), (short)1);
        BitConverter.TryWriteBytes(data.AsSpan(14), (short)bits);
        for (int i = header; i + 2 < data.Length; i += bits / 8)
        {
            (data[i], data[i + 1], data[i + 2]) = (10, 20, 200);
            if (bits == 32)
            {
                data[i + 3] = 255;
            }
        }

        return data;
    }

    private async Task Copy(ClipboardHub hub, string text)
    {
        _content = new ClipboardContent(Text: text);
        await hub.ReadAsync();
    }

    private ClipboardHub Hub(bool on = false)
    {
        var hub = new ClipboardHub(_clock, Dispatcher.CurrentDispatcher, new ProtectedFile(FilePath, ClipboardHub.FileBytes), () =>
        {
            _reads++;
            return _content;
        });
        hub.Apply(on);
        return hub;
    }

    private static byte[] Png(int width, int height)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(
            width, height, 96, 96, PixelFormats.Bgra32, null, new byte[width * height * 4], width * 4)));
        using var file = new MemoryStream();
        encoder.Save(file);
        return file.ToArray();
    }

    private static void Run(Action test)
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

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 5, 4, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
