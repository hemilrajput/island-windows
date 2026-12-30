using System.Text;
using Island.Core.Clips;

namespace Island.Core.Tests.Clips;

public class ClipHistoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("hello", ClipKind.Text)]
    [InlineData(" https://example.com/a?b=1 ", ClipKind.Link)]
    [InlineData("see https://example.com", ClipKind.Text)]
    [InlineData("javascript:alert(1)", ClipKind.Text)]
    [InlineData("https://", ClipKind.Text)]
    public void Recognises_links_and_keeps_the_exact_text(string text, ClipKind kind)
    {
        ClipItem item = ClipItem.FromText(text, Now)!;
        Assert.Equal((kind, text), (item.Kind, item.Text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" \r\n ")]
    [InlineData("-----BEGIN OPENSSH PRIVATE KEY-----\nabc")]
    [InlineData("-----BEGIN PRIVATE KEY-----")]
    [InlineData("PuTTY-User-Key-File-3: ssh-ed25519")]
    public void Empty_text_and_private_keys_are_never_kept(string? text) => Assert.Null(ClipItem.FromText(text, Now));

    [Fact]
    public void Limits_and_preview()
    {
        Assert.Null(ClipItem.FromText(new string('a', ClipItem.MaximumText + 1), Now));
        Assert.Null(ClipItem.FromPicture(new byte[ClipItem.MaximumPicture + 1], 1, 1, Now));
        Assert.Null(ClipItem.FromFiles([], Now));
        Assert.Equal("a b evil", ClipItem.FromText("a\r\nb \u202Eevil", Now)!.Preview.Replace("  ", " "));
    }

    [Fact]
    public void Copying_again_moves_up_and_keeps_the_pin()
    {
        ClipHistory history = Text("a", "b", "c");
        history = history.Pin(history.Items[2].Id, true).Add(ClipItem.FromText("a", Now.AddHours(1))!);
        Assert.Equal(["a", "c", "b"], history.Items.Select(i => i.Text));
        Assert.True(history.Items[0].IsPinned);
        Assert.Equal(Now.AddHours(1), history.Items[0].CopiedAt);
    }

    [Fact]
    public void Old_items_make_room_and_pinned_ones_never_do()
    {
        ClipHistory history = Text("first");
        history = history.Pin(history.Items[0].Id, true);
        for (int i = 0; i < ClipHistory.MaximumItems + 20; i++)
        {
            history = history.Add(ClipItem.FromText($"{i}", Now)!);
        }

        Assert.Equal((ClipHistory.MaximumItems, "first"), (history.Items.Count, history.Items[^1].Text));
        for (int i = 0; i < 8; i++)
        {
            history = history.Add(ClipItem.FromPicture(Picture(5 * 1024 * 1024, i), 10, 10, Now)!);
        }

        Assert.True(history.Items.Sum(i => (long)i.Size) <= ClipHistory.MaximumSize);
        Assert.Equal("first", history.Items[^1].Text);
    }

    [Fact]
    public void Everything_but_pins_expires_after_ten_hours()
    {
        ClipHistory history = Text("keep").Add(ClipItem.FromText("late", Now.AddHours(1))!);
        Assert.Equal(Now.AddHours(10), history.NextExpiry);
        history = history.Pin(history.Items[1].Id, true);
        Assert.Equal(2, history.Expire(Now.AddHours(10.9)).Items.Count);
        history = history.Expire(Now.AddHours(11));
        Assert.Equal("keep", Assert.Single(history.Items).Text);
        Assert.Null(history.NextExpiry);
        Assert.Single(Text("a", "b").Pin(Guid.NewGuid(), true).Add(history.Items[0]).Clear().Items);
    }

    [Fact]
    public void Search_needs_every_word_and_shows_pins_first()
    {
        ClipHistory history = Text("Build failed in web", "build ok", "web build passed").Add(ClipItem.FromPicture(Picture(9, 1), 640, 480, Now)!);
        history = history.Pin(history.Items.Single(i => i.Text.StartsWith("Build", StringComparison.Ordinal)).Id, true);
        Assert.Equal(["Build failed in web", "web build passed"], history.Find("WEB build").Select(i => i.Text));
        Assert.Equal(4, history.Find(" ").Count);
        Assert.Empty(history.Find("640"));
    }

    [Fact]
    public void Only_pins_are_written_and_they_come_back_whole()
    {
        ClipHistory history = Text("private words", "snippet").Add(ClipItem.FromPicture(Picture(2000, 3), 20, 10, Now)!);
        history = history.Pin(history.Items[0].Id, true).Pin(history.Items[1].Id, true);
        byte[] written = history.WritePinned();
        Assert.DoesNotContain("private words", Encoding.UTF8.GetString(written));
        IReadOnlyList<ClipItem> read = ClipHistory.ReadPinned(written)!.Items;
        Assert.Equal(2, read.Count);
        Assert.All(read.Zip(history.Items), p => Assert.True(p.First.Matches(p.Second) && p.First.Id == p.Second.Id && p.First.IsPinned));
    }

    [Fact]
    public void Too_many_or_too_large_pins_are_refused()
    {
        ClipHistory history = Text([.. Enumerable.Range(0, ClipHistory.MaximumPinned + 1).Select(i => $"{i}")]);
        foreach (ClipItem item in history.Items)
        {
            history = history.Pin(item.Id, true);
        }

        Assert.Equal(ClipHistory.MaximumPinned, history.Items.Count(i => i.IsPinned));
        ClipHistory large = ClipHistory.Empty.Add(ClipItem.FromPicture(Picture(5_000_000, 1), 1, 1, Now)!).Add(ClipItem.FromPicture(Picture(5_000_000, 2), 1, 1, Now)!);
        large = large.Pin(large.Items[0].Id, true).Pin(large.Items[1].Id, true);
        Assert.Single(large.Items, i => i.IsPinned);
        Assert.False(large.Pin(large.Items[0].Id, false).Items[0].IsPinned);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"version\":1}")]
    [InlineData("{\"version\":2,\"pinned\":[]}")]
    [InlineData("{\"version\":1,\"pinned\":[{\"id\":\"6f9619ff-8b86-d011-b42d-00cf4fc964ff\",\"kind\":\"Picture\",\"text\":\"a\",\"copied\":\"2026-01-01T00:00:00Z\"}]}")]
    [InlineData("{\"version\":1,\"pinned\":[{\"id\":1}]}")]
    public void Damaged_file_is_refused(string text) => Assert.Null(ClipHistory.ReadPinned(Encoding.UTF8.GetBytes(text)));

    private static ClipHistory Text(params string[] texts) =>
        texts.Aggregate(ClipHistory.Empty, (h, t) => h.Add(ClipItem.FromText(t, Now)!));

    private static byte[] Picture(int size, int seed)
    {
        byte[] bytes = new byte[size];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }
}
