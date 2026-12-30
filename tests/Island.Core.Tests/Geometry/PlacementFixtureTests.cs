using System.Text.Json;
using Island.Core.Geometry;

namespace Island.Core.Tests.Geometry;

/// <summary>G01-G12, copied verbatim from TEST_PLAN.md section 1.</summary>
public class PlacementFixtureTests
{
    private sealed record Fixture(
        string Id, int[] Work, int Dpi, int[] Size, string Anchor, int Offset, int Gap, int[]? Expected);

    private static readonly Dictionary<string, Fixture> Fixtures = Load();

    public static TheoryData<string> Ids => [.. Fixtures.Keys];

    [Fact]
    public void All_twelve_fixtures_are_present() =>
        Assert.Equal(Enumerable.Range(1, 12).Select(i => $"G{i:00}"), Fixtures.Keys.Order());

    [Theory]
    [MemberData(nameof(Ids))]
    public void Matches_expected_rectangle(string id)
    {
        Fixture f = Fixtures[id];
        var panel = new PanelSpec(
            new Dip(f.Size[0]), new Dip(f.Size[1]), Enum.Parse<PanelAnchor>(f.Anchor, ignoreCase: true),
            new Dip(f.Offset), new Dip(f.Gap));

        PixelRect? actual = PlacementPolicy.CalculateBounds(Rect(f.Work), f.Dpi, panel);

        Assert.Equal(f.Expected is null ? null : Rect(f.Expected), actual);
    }

    private static PixelRect Rect(int[] v) => new(v[0], v[1], v[2], v[3]);

    private static Dictionary<string, Fixture> Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "geometry.json");
        return JsonSerializer.Deserialize<Fixture[]>(File.ReadAllText(path), JsonSerializerOptions.Web)!
            .ToDictionary(f => f.Id);
    }
}
