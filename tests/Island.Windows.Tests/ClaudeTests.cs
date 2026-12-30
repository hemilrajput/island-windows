using System.IO;
using System.Windows;
using System.Windows.Automation;
using Island.Core.Agents;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Desktop;
using Island.Windows.Agents;
using static Island.Windows.Tests.CardPageTests;

namespace Island.Windows.Tests;

/// <summary>Works on made-up settings files in a folder of its own. The real ones are never read.</summary>
[Collection("Windows")]
public sealed class ClaudeTests : IDisposable
{
    private const string Existing = """{ "model": "x", "hooks": { "Stop": [ { "hooks": [ { "type": "command", "command": "other.exe" } ] } ] } }""";
    private readonly string _home = Directory.CreateTempSubdirectory("IslandTests-").FullName;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    [Fact]
    public void Every_folder_that_claude_code_uses_is_found()
    {
        Directory.CreateDirectory(Path.Combine(_home, ".claude"));
        Directory.CreateDirectory(Path.Combine(_home, ".claude-work", "projects")); // Used, but without settings so far.
        Folder(".claude-home", "{}");
        Directory.CreateDirectory(Path.Combine(_home, ".claude-empty"));
        Directory.CreateDirectory(Path.Combine(_home, ".claudette", "projects"));
        string custom = Path.Combine(_home, "elsewhere");
        Assert.Equal(["elsewhere", ".claude", ".claude-home", ".claude-work"], Names(ClaudeSettings.Find(_home, custom)));
        Assert.Equal(3, ClaudeSettings.Find(_home, Path.Combine(_home, ".claude")).Files.Count); // Named twice, found once.
        Assert.Empty(ClaudeSettings.Find(Path.Combine(_home, "nobody"), null).Files);

        static IEnumerable<string> Names(ClaudeSettings settings) => settings.Files.Select(f => Path.GetFileName(Path.GetDirectoryName(f)!));
    }

    [Fact]
    public void Connecting_adds_only_our_entries_and_disconnecting_takes_only_them_out()
    {
        string file = Folder(".claude", Existing), empty = Path.Combine(_home, ".claude-new", "settings.json");
        var settings = new ClaudeSettings([Path.GetDirectoryName(file)!, Path.GetDirectoryName(empty)!]);
        Assert.Equal(new ClaudeFolders(2, 0), settings.Read());
        Assert.Empty(settings.Connect(@"C:\Example\island.exe"));
        Assert.Equal(new ClaudeFolders(2, 2), settings.Read());
        Assert.Contains("other.exe", File.ReadAllText(file));
        Assert.Equal(Existing, File.ReadAllText($"{file}.island-backup"));

        Assert.Empty(settings.Disconnect());
        Assert.Equal(new ClaudeFolders(2, 0), settings.Read());
        Assert.Contains("other.exe", File.ReadAllText(file));
        Assert.DoesNotContain("island.exe", File.ReadAllText(file) + File.ReadAllText(empty));
        Assert.Empty(Directory.GetFiles(_home, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public void Uninstalling_takes_out_only_what_starts_this_copy_in_every_folder()
    {
        const string Mine = @"C:\Example\Programs\Island\island.exe", Other = @"D:\Example\build\island.exe";
        string first = Folder(".claude", Existing), second = Folder(".claude-work", "{}"), other = Folder(".claude-home", "{}");
        Folder(".claude-odd", "{ /* mine */ }"); // Nothing of Island in it.
        Assert.Empty(new ClaudeSettings([Path.GetDirectoryName(first)!, Path.GetDirectoryName(second)!]).Connect(Mine));
        Assert.Empty(new ClaudeSettings([Path.GetDirectoryName(other)!]).Connect(Other));
        string kept = File.ReadAllText(other);

        ClaudeSettings all = ClaudeSettings.Find(_home, null);
        Assert.Empty(all.Remove(Mine.ToUpperInvariant()));
        Assert.Equal((false, false), (HookConfiguration.IsConnected(File.ReadAllText(first)), HookConfiguration.IsConnected(File.ReadAllText(second))));
        Assert.Contains("other.exe", File.ReadAllText(first));
        Assert.Equal(kept, File.ReadAllText(other));

        string odd = Folder(".claude-odd", "{ /* mine */ \"command\": \"island.exe\" }");
        Assert.Equal([odd], all.Remove(Mine)); // It cannot be read, and may start a program that is about to go.
    }

    [Fact]
    public void File_with_comments_is_left_alone()
    {
        const string Commented = "{ /* mine */ \"model\": \"x\" }";
        string file = Folder(".claude", Commented);
        var settings = new ClaudeSettings([Path.GetDirectoryName(file)!]);
        Assert.Equal([file], settings.Connect(@"C:\Example\island.exe"));
        Assert.Equal(Commented, File.ReadAllText(file));
        Assert.Throws<IOException>(() => ClaudeSettings.Replace(file, "something else", "{}")); // Changed by someone meanwhile.
        Assert.Equal(Commented, File.ReadAllText(file));
    }

    [Fact]
    public void One_click_on_the_card_connects_and_switches_the_status_on() => Run(() =>
    {
        string file = Folder(".claude", Existing), program = Path.Combine(_home, "island.exe");
        var claude = new ClaudeHub(() => ClaudeSettings.Find(_home, null), program);
        List<bool> wanted = [];
        claude.ReceiveRequested += on =>
        {
            wanted.Add(on);
            claude.Apply(on);
        };
        claude.Apply(false);
        Desk.Finish(claude.Work);
        Assert.Equal((ClaudeState.Off, Existing), (claude.State, File.ReadAllText(file))); // Looking changes nothing.

        using var tasks = new TaskHub(TimeProvider.System, System.Windows.Threading.Dispatcher.CurrentDispatcher);
        var list = new TaskListView();
        list.UpdateCard(tasks, PrivacyReason.Unsaved, claude);
        Assert.Equal((Visibility.Visible, Visibility.Visible), (list.Visibility, list.ConnectButton.Visibility));
        Click(list.ConnectButton);
        Desk.Finish(claude.Work);
        Assert.StartsWith("A part of Island is missing", claude.Note); // The program that Claude Code would start.
        Assert.Equal((Existing, 0), (File.ReadAllText(file), wanted.Count));

        File.WriteAllText(program, string.Empty);
        claude.Connect();
        claude.Connect(); // A second click changes nothing.
        Desk.Finish(claude.Work);
        Assert.Equal([true], wanted);
        Assert.Equal((ClaudeState.On, false), (claude.State, claude.OffersMore));
        Assert.True(HookConfiguration.IsConnected(File.ReadAllText(file)));
        list.UpdateCard(tasks, PrivacyReason.Unsaved, claude);
        Assert.Equal(Visibility.Collapsed, list.ConnectButton.Visibility);
        Assert.StartsWith("Claude is connected.", list.ToolNote.Text);

        tasks.Report(new TaskReport(Guid.NewGuid(), Guid.NewGuid(), 1, TaskSource.ClaudeCode, "claude-code", TaskActivity.AgentTurn, TaskState.Running, tasks.Now));
        list.UpdateCard(tasks, PrivacyReason.Unsaved, claude);
        Assert.Equal(Visibility.Collapsed, list.Tool.Visibility); // The session itself says enough.
        var row = (TaskRow)list.List.Items[0]!;
        Assert.Equal(("Claude Code · Working", StatusMark.Claude, "", "Working"), (row.Text, row.ToolGlyph, row.Project, row.State));
        list.UpdateCard(tasks, PrivacyReason.Mirrored, claude);
        Assert.Equal((0, "1 task active", Visibility.Collapsed), (list.RowCount, list.ToolNote.Text, list.ConnectButton.Visibility));

        Folder(".claude-work", "{}");
        claude.Look();
        Desk.Finish(claude.Work);
        Assert.True(claude.OffersMore);
        Assert.StartsWith("Claude is connected in 1 of 2", claude.Note);

        claude.Disconnect();
        Desk.Finish(claude.Work);
        Assert.Equal([true, false], wanted);
        Assert.Equal((ClaudeState.Off, false), (claude.State, HookConfiguration.IsConnected(File.ReadAllText(file))));
    });

    [Theory]
    [InlineData(PrivacyReason.None, "Build failed", "demo", true)]
    [InlineData(PrivacyReason.Unsaved, "Build failed", "", true)]
    [InlineData(PrivacyReason.Mirrored, "Task needs attention", "", false)] // Others may be watching.
    public void Banner_says_what_happened_and_no_more_than_the_display_may(PrivacyReason reason, string title, string note, bool tool) => Run(() =>
    {
        using var tasks = new TaskHub(TimeProvider.System, System.Windows.Threading.Dispatcher.CurrentDispatcher);
        Report(tasks, "demo", TaskState.Failed);
        var window = new IslandWindow { ShowActivated = false, Left = 0, Top = 0, Width = 400, Height = 80 };
        window.SetView(IslandView.Banner);
        window.Show();
        window.SetAlert(Alert(tasks.Snapshot.Items[0]), reason, inline: false, canOpen: true);
        Assert.Equal((title, note, tool), (window.BannerText.Text, window.BannerNote.Text, window.BannerTool.Text.Length > 0));
        Assert.Equal(reason == PrivacyReason.None, Words(window).Contains("demo"));
        int asked = 0;
        window.SourceRequested += () => asked++;
        Click(window.BannerOpen);
        Assert.Equal((1, "Go to it"), (asked, AutomationProperties.GetName(window.BannerOpen)));
        window.SetAlert(null, reason, inline: false);
        Assert.Equal((Visibility.Collapsed, ""), (window.BannerOpen.Visibility, window.BannerText.Text));
        window.Close();
    });

    private string Folder(string name, string settings)
    {
        string file = Path.Combine(Directory.CreateDirectory(Path.Combine(_home, name)).FullName, "settings.json");
        File.WriteAllText(file, settings);
        return file;
    }
}
