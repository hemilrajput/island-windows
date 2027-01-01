using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;

namespace Island.Core.Tests.Geometry;

public class TaskbarPolicyTests
{
    private static readonly PixelRect Bar = new(0, 1032, 1920, 1080);

    private static Surface Screen(int left = 0, int work = 1032, int dpi = 96) => new(
        new SurfaceId(Guid.NewGuid()), null, new PixelRect(left, 0, left + 1920, 1080), new PixelRect(left, 0, left + 1920, work), dpi, true, false, false);

    private static PixelRect Button(int left, int right) => new(left, 1032, right, 1080);

    private static EffectiveDisplay Display(int offset = 0) => DisplayPolicy.Resolve(Screen(), IslandSettings.Default with
    {
        Shape = IslandShape.Taskbar, Defaults = new DisplayDefaults { OffsetXDip = offset, Anchor = PanelAnchor.RightSide }, // The anchor does not count.
    });

    [Fact]
    public void Start_of_the_taskbar_comes_first_when_the_apps_are_centred()
    {
        TaskbarRoom room = TaskbarPolicy.FindRoom(Screen(), new([Bar], [Button(1700, 1920), Button(700, 1200)]))!;
        Assert.Equal(new TaskbarRoom(Button(0, 700), false), room);
        Assert.Equal(new PixelRect(8, 1038, 176, 1074), TaskbarPolicy.OnTaskbar(room, 96, Display().Compact));
        Assert.Equal(new PixelRect(8, 1036, 368, 1076), TaskbarPolicy.OnTaskbar(room, 96, Display().LowBanner));
        Assert.Equal(108, TaskbarPolicy.OnTaskbar(room, 96, Display(100).Compact)!.Value.Left);
        Assert.Equal(692, TaskbarPolicy.OnTaskbar(room, 96, Display(4096).Compact)!.Value.Right);
    }

    [Fact]
    public void Free_part_next_to_the_clock_is_used_when_the_apps_start_at_the_left()
    {
        TaskbarRoom room = TaskbarPolicy.FindRoom(Screen(), new([Bar], [Button(0, 300), Button(200, 600), Button(1700, 1920)]))!;
        Assert.Equal(new TaskbarRoom(Button(600, 1700), true), room);
        PixelRect sign = TaskbarPolicy.OnTaskbar(room, 96, PanelSpec.Compact with { Width = new Dip(40) })!.Value;
        Assert.Equal((1700 - 8 - 40, 1700 - 8), (sign.Left, sign.Right)); // Small on purpose.
        PixelRect small = TaskbarPolicy.OnTaskbar(room, 96, Display().Compact)!.Value;
        Assert.Equal((1524, 1692), (small.Left, small.Right));
        PixelRect card = TaskbarPolicy.Above(Screen().Work, 96, Display().Expanded(new Dip(300)), small, room.AtEnd)!.Value;
        Assert.Equal(new PixelRect(1692 - 580, 724, 1692, 1024), card);
    }

    [Fact]
    public void Nothing_lies_on_a_taskbar_that_is_full_hidden_missing_or_not_read()
    {
        TaskbarLayout free = new([Bar], [Button(700, 1200)]);
        Assert.NotNull(TaskbarPolicy.FindRoom(Screen(), free));
        Assert.Null(TaskbarPolicy.FindRoom(Screen(), new([Bar], [Button(50, 1900)])));
        Assert.Null(TaskbarPolicy.FindRoom(Screen(work: 1080), free)); // It hides by itself.
        Assert.Null(TaskbarPolicy.FindRoom(Screen(left: 1920), free)); // Another display has it.
        Assert.Null(TaskbarPolicy.FindRoom(Screen(), new([Bar], [])));
        Assert.Null(TaskbarPolicy.FindRoom(Screen(), TaskbarLayout.Unknown));
        Assert.Null(TaskbarPolicy.OnTaskbar(new(new PixelRect(0, 1050, 700, 1080), false), 96, Display().Compact)); // Too low.
    }

    [Fact]
    public void Island_covers_no_button_and_the_card_covers_no_taskbar()
    {
        var random = new Random(7);
        for (int i = 0; i < 2000; i++)
        {
            int dpi = new[] { 96, 120, 144, 192 }[random.Next(4)], high = 48 * dpi / 96, left = random.Next(-3000, 3000), wide = random.Next(1000, 4000);
            var all = new PixelRect(left, -500, left + wide, 900);
            var screen = new Surface(new SurfaceId(Guid.NewGuid()), null, all, all with { Bottom = 900 - high }, dpi, true, false, false);
            PixelRect[] taken = [.. Enumerable.Range(0, random.Next(1, 8)).Select(_ =>
            {
                int at = left + random.Next(wide - 60);
                return new PixelRect(at, 900 - high, at + random.Next(20, 300), 900);
            })];
            if (TaskbarPolicy.FindRoom(screen, new([new PixelRect(left, 900 - high, left + wide, 900)], taken)) is not { } room)
            {
                continue;
            }

            EffectiveDisplay display = Display(random.Next(-500, 500));
            foreach (PanelSpec panel in new[] { display.Compact, display.Active, display.LowBanner })
            {
                PixelRect small = TaskbarPolicy.OnTaskbar(room, dpi, panel)!.Value;
                Assert.True(new PixelRect(left, 900 - high, left + wide, 900).Contains(small));
                Assert.DoesNotContain(taken, t => t.Left < small.Right && t.Right > small.Left);
                Assert.True(screen.Work.Contains(TaskbarPolicy.Above(screen.Work, dpi, display.Largest, small, room.AtEnd)!.Value));
            }
        }
    }

    [Fact]
    public void Style_is_saved_and_the_island_waits_above_the_taskbar_without_room()
    {
        IslandSettings settings = IslandSettings.Default with { Shape = IslandShape.Taskbar };
        Assert.Contains("\"taskbar\"", System.Text.Encoding.UTF8.GetString(SettingsJson.Write(settings)));
        PanelSpec compact = Display().Compact;
        Assert.Equal((false, ScreenEdge.None), (compact.OnSide, compact.Touches));
        Assert.Equal(new PixelRect(8, 988, 176, 1024), PlacementPolicy.CalculateBounds(Screen().Work, 96, compact));
    }
}
