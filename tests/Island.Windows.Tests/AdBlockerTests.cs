using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows.Threading;
using Island.Core.Media;
using Island.Desktop;
using static Island.Windows.Tests.CardPageTests;

namespace Island.Windows.Tests;

/// <summary>Uses a made-up program and a made-up GitHub. Nothing is downloaded.</summary>
[Collection("Windows")]
public class AdBlockerTests
{
    private const string First = "2026.101.1", Second = "2026.202.2";

    [Fact]
    public void Copy_is_downloaded_once_kept_and_deleted_when_switched_off() => Try((folder, clock, web) =>
    {
        using (AdBlocker blocker = Make(folder, clock, web))
        {
            blocker.Apply(false);
            Finish(blocker);
            blocker.Refresh();
            Assert.Empty(web.Asked); // Off means that nobody is asked.
            blocker.Apply(true);
            Assert.Equal((BlockerState.Getting, null), (blocker.State, blocker.Folder));
            Finish(blocker);
            Assert.Equal((BlockerState.Ready, First), (blocker.State, blocker.Version));
            Assert.True(File.Exists(Path.Combine(blocker.Folder!, "js", "a.js")));
            Assert.Equal(2, web.Asked.Count);
            Assert.All(web.Asked, a => Assert.DoesNotContain("Island", a, StringComparison.OrdinalIgnoreCase));
        }

        web.Asked.Clear();
        using (AdBlocker again = Make(folder, clock, web)) // The next start.
        {
            int changes = 0;
            again.Changed += () => changes++;
            again.Apply(true);
            Assert.Equal((BlockerState.Ready, First, 1), (again.State, again.Version, changes));
            again.Refresh();
            Assert.Empty(web.Asked); // Still fresh.
            again.Apply(false);
            Assert.Equal((BlockerState.Off, null, string.Empty), (again.State, again.Folder, again.Describe()));
            again.Apply(true); // At once. It must not find the copy that is being deleted.
            Assert.Equal(BlockerState.Getting, again.State);
            Finish(again);
            Assert.True(File.Exists(Path.Combine(again.Folder!, "manifest.json")));
            again.Apply(false);
            Finish(again);
            Assert.False(Directory.Exists(folder));
        }
    });

    [Fact]
    public void Newer_copy_is_looked_for_every_few_days_and_the_old_one_goes_at_the_next_start() => Try((folder, clock, web) =>
    {
        using (AdBlocker blocker = Make(folder, clock, web))
        {
            blocker.Apply(true);
            Finish(blocker);
            web.Asked.Clear();
            clock.Now += AdBlocker.Fresh;
            blocker.Refresh();
            Finish(blocker);
            Assert.Single(web.Asked); // The same version is not downloaded again.
            blocker.Refresh();
            Assert.Single(web.Asked);

            web.Version = Second;
            clock.Now += AdBlocker.Fresh;
            string old = blocker.Folder!;
            blocker.Refresh();
            Assert.Equal((BlockerState.Ready, First), (blocker.State, blocker.Version)); // It works on meanwhile.
            Finish(blocker);
            Assert.Equal(Second, blocker.Version);
            Assert.True(Directory.Exists(old)); // A window may still use it.
        }

        using AdBlocker next = Make(folder, clock, web);
        next.Apply(true);
        Assert.Equal([Second], Directory.GetDirectories(folder).Select(Path.GetFileName));
    });

    [Theory]
    [InlineData("fingerprint")]
    [InlineData("escape")]
    [InlineData("version")]
    [InlineData("offline")]
    [InlineData("answer")]
    public void Wrong_file_is_never_used_and_another_try_comes_later(string wrong) => Try((folder, clock, web) =>
    {
        web.Wrong = wrong;
        using AdBlocker blocker = Make(folder, clock, web);
        blocker.Apply(true);
        Finish(blocker);
        Assert.Equal((BlockerState.Missing, null), (blocker.State, blocker.Folder));
        Assert.Contains("tries again", blocker.Describe());
        Assert.False(File.Exists(Path.Combine(folder, "..", "escaped.txt")));
        int asked = web.Asked.Count;
        blocker.Refresh();
        Assert.Equal(asked, web.Asked.Count); // Not on every click.

        web.Wrong = null;
        clock.Now += AdBlocker.Again;
        blocker.Refresh();
        Finish(blocker);
        Assert.Equal(BlockerState.Ready, blocker.State);
    });

    [Fact]
    public void Failed_look_for_a_newer_copy_keeps_the_one_that_works() => Try((folder, clock, web) =>
    {
        using AdBlocker blocker = Make(folder, clock, web);
        blocker.Apply(true);
        Finish(blocker);
        (web.Wrong, web.Version) = ("fingerprint", Second);
        clock.Now += AdBlocker.Fresh;
        blocker.Refresh();
        Finish(blocker);
        Assert.Equal((BlockerState.Ready, First), (blocker.State, blocker.Version));
        blocker.Refuse();
        Assert.Contains("ads can appear", blocker.Describe());
    });

    private static AdBlocker Make(string folder, ManualClock clock, Web web) => new(folder, clock, web);

    private static void Finish(AdBlocker blocker)
    {
        long until = Environment.TickCount64 + 5000;
        while (!blocker.Work.IsCompleted)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Thread.Sleep(2);
            Assert.True(Environment.TickCount64 < until, "It never finished.");
        }

        blocker.Work.GetAwaiter().GetResult();
    }

    private static void Try(Action<string, ManualClock, Web> test) => Run(() =>
    {
        string outer = Directory.CreateTempSubdirectory("IslandTests-").FullName;
        try
        {
            using var web = new Web();
            test(Path.Combine(outer, "blocker"), new ManualClock { Now = DateTimeOffset.UtcNow }, web);
        }
        finally
        {
            Directory.Delete(outer, recursive: true);
        }
    });

    private sealed class Web : HttpMessageHandler
    {
        public string Version { get; set; } = First;

        public string? Wrong { get; set; }

        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add($"{request.RequestUri} {request.Headers}");
            if (Wrong == "offline")
            {
                throw new HttpRequestException("offline");
            }

            byte[] package = Pack();
            string name = $"uBOLite_{Version}.edge.zip";
            string fingerprint = Convert.ToHexStringLower(SHA256.HashData(Wrong == "fingerprint" ? [1] : package));
            HttpContent content = request.RequestUri == BlockerRelease.Latest
                ? new StringContent(Wrong == "answer" ? "<html>" : $$"""
                    {"tag_name":"{{Version}}","assets":[{"name":"{{name}}","size":{{package.Length}},"digest":"sha256:{{fingerprint}}",
                     "browser_download_url":"https://github.com/uBlockOrigin/uBOL-home/releases/download/{{Version}}/{{name}}"}]}
                    """)
                : new ByteArrayContent(package);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }

        private byte[] Pack()
        {
            using var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                Add("manifest.json", $$"""{"version":"{{(Wrong == "version" ? "1.0" : Version)}}"}""");
                Add("js/a.js", "// nothing");
                if (Wrong == "escape")
                {
                    Add("../../../escaped.txt", "x");
                }

                void Add(string name, string text)
                {
                    ZipArchiveEntry entry = zip.CreateEntry(name);
                    entry.LastWriteTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); // The same bytes every time.
                    using var writer = new StreamWriter(entry.Open());
                    writer.Write(text);
                }
            }

            return stream.ToArray();
        }
    }
}
