using System.Text;
using Island.Core.Settings;
using Island.Core.Taskbar;

namespace Island.Core.Tests.Taskbar;

public class BarAppsTests
{
    private static readonly ListedApp Mail = new("Mail!App"), Browser = new("Browser", @"C:\b\browser.exe"), Notes = new("Notes", @"C:\n\notes.exe");

    [Fact]
    public void Apps_keep_the_order_of_windows_and_get_their_windows()
    {
        IReadOnlyList<BarApp> apps = BarApps.Merge([Mail, Browser, Notes],
        [
            new(9, null, @"c:\B\Browser.exe", IsActive: true), new(3, "browser", @"C:\b\browser.exe"), new(5, "mail!app", @"C:\host.exe"),
        ]);
        Assert.Equal(["Mail!App", "Browser", "Notes"], apps.Select(a => a.Key));
        Assert.Equal([3L, 9L], apps[1].Windows.Select(w => w.Window)); // Not by which is in front.
        Assert.Equal((true, true, false), (apps[1].IsRunning, apps[1].IsActive, apps[1].WouldMinimize));
        Assert.True(apps[0].IsRunning);
        Assert.False(apps[2].IsRunning);
    }

    [Fact]
    public void App_in_a_browser_window_is_an_app_of_its_own_and_unknown_ones_come_last()
    {
        IReadOnlyList<BarApp> apps = BarApps.Merge([Browser, new ListedApp("Browser.Site")],
        [
            new(1, "Browser.Site", @"C:\b\browser.exe"), new(2, null, @"C:\new.exe"), new(4, null, @"c:\NEW.exe"), new(3, null, null),
        ]);
        Assert.Equal([0, 1, 2, 1], apps.Select(a => a.Windows.Count));
        Assert.Equal(@"C:\new.exe", apps[2].Path);
    }

    [Fact]
    public void App_that_updated_itself_is_still_the_pinned_one()
    {
        ListedApp pinned = new("git", @"C:\Git\git.exe");
        IReadOnlyList<BarApp> apps = BarApps.Merge([pinned],
            [new(1, null, @"c:\git\app-3.4\Git.exe"), new(2, null, @"C:\git\app-3.4\other.exe"), new(3, null, @"C:\Gitter\git.exe")]);
        Assert.Equal([1, 1, 1], apps.Select(a => a.Windows.Count));
        Assert.Equal(1, apps[0].Windows[0].Window);
    }

    [Fact]
    public void Program_that_windows_lists_by_its_path_comes_once()
    {
        BarApp app = Assert.Single(BarApps.Merge([new ListedApp(@"C:\tools\x.exe")], [new(1, null, @"c:\tools\X.exe")]));
        Assert.True(app.IsRunning);
    }

    [Fact]
    public void Program_comes_from_a_window_when_windows_does_not_name_it() =>
        Assert.Equal(@"C:\x.exe", BarApps.Merge([new ListedApp("x")], [new(1, "x", @"C:\x.exe")])[0].Path);

    [Fact]
    public void Click_takes_only_the_one_active_window_away()
    {
        BarApp With(params BarWindowInfo[] windows) => new("a", "a", null, windows);
        Assert.True(With(new BarWindowInfo(1, null, null, IsActive: true)).WouldMinimize);
        Assert.False(With(new BarWindowInfo(1, null, null)).WouldMinimize);
        Assert.False(With(new BarWindowInfo(1, null, null, true, true)).WouldMinimize);
        Assert.False(With(new(1, null, null, true), new(2, null, null)).WouldMinimize);
        Assert.False(With().WouldMinimize);
    }

    [Theory]
    [InlineData(1536)]
    [InlineData(1920)]
    [InlineData(1280)]
    public void Dock_touches_neither_the_island_nor_the_clock(double bar)
    {
        for (int apps = 0; apps <= 20; apps++)
        {
            double width = BarLayout.AppWidth(bar, 230, 99, apps), dock = 99 + (width * apps), start = BarLayout.DockStart(bar, 230, dock);
            Assert.InRange(width, BarLayout.Narrowest, BarLayout.Widest);
            Assert.True(start >= BarLayout.Gap && start + dock <= bar - 230 - BarLayout.Island);
        }

        Assert.Equal((bar - 250) / 2, BarLayout.DockStart(bar, 230, 250)); // In the middle while there is room.
    }

    [Fact]
    public void Own_taskbar_is_off_and_written_only_when_on()
    {
        Assert.DoesNotContain("ownTaskbar", Encoding.UTF8.GetString(SettingsJson.Write(IslandSettings.Default)));
        byte[] on = SettingsJson.Write(IslandSettings.Default with { OwnTaskbar = true });
        Assert.True(SettingsJson.Read(on).Settings!.OwnTaskbar);
    }
}
