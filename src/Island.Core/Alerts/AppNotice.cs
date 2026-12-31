using System.Text;
using Island.Core.Settings;

namespace Island.Core.Alerts;

/// <summary>A notification that another app gave to Windows. Memory only, and gone with its banner.</summary>
/// <param name="AppId">What Windows calls the app, to open it. Empty when it did not say.</param>
/// <param name="Lines">Without breaks and control characters, the heading first.</param>
public sealed record AppNotice(string App, string AppId, IReadOnlyList<string> Lines, byte[]? Logo = null)
{
    public const int MaximumLength = 200, MaximumLines = 4;

    /// <summary>The texts come from other people, so they are kept short and on one line.</summary>
    public static AppNotice Create(string? app, string? appId, IEnumerable<string?> lines, byte[]? logo = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        string name = Clean(app);
        return new AppNotice(
            name.Length > 0 ? name : "Another app", appId ?? string.Empty,
            [.. lines.Select(Clean).Where(l => l.Length > 0).Take(MaximumLines)], logo);
    }

    /// <summary>
    /// Whether the user wants to know only that this app has something. A browser names the website in a line of its own.
    /// </summary>
    public bool IsFrom(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return names.Any(n => App.Equals(n, StringComparison.OrdinalIgnoreCase)
            || Lines.Any(l => !l.Contains(' ') && l.Split('.').SkipLast(1).Contains(n, StringComparer.OrdinalIgnoreCase)));
    }

    private static string Clean(string? text)
    {
        var clean = new StringBuilder();
        foreach (Rune rune in (text ?? string.Empty).EnumerateRunes())
        {
            if (clean.Length >= MaximumLength)
            {
                return clean.ToString().TrimEnd() + "…";
            }

            if (Rune.IsWhiteSpace(rune) || Rune.IsControl(rune))
            {
                if (clean.Length > 0 && clean[^1] != ' ')
                {
                    clean.Append(' ');
                }
            }
            else if (Rune.GetUnicodeCategory(rune) != System.Globalization.UnicodeCategory.Format || rune.Value == 0x200D) // Joins emoji.
            {
                clean.Append(rune);
            }
        }

        return clean.ToString().TrimEnd();
    }
}

/// <param name="HidesText">The user wants only the app's name, on every display.</param>
public sealed record AppAlert(AppNotice Notice, bool HidesText, DateTimeOffset NoticedAt) : Alert(Guid.NewGuid(), NoticedAt)
{
    /// <summary>A little longer to read, but a task that comes meanwhile must still be fresh afterwards.</summary>
    public override TimeSpan Duration => AlertCoordinator.Freshness * 0.9;

    /// <summary>Several can come at once, and each should be seen.</summary>
    public override TimeSpan Freshness => TimeSpan.FromSeconds(30);

    /// <summary>What it says, or that it says something.</summary>
    public string Message => HidesText ? "New message" : Notice.Lines.Count > 0 ? string.Join(" · ", Notice.Lines) : "New notification";

    public override string Text(PrivacyLevel privacy) =>
        privacy == PrivacyLevel.Details ? $"{Notice.App}: {Message}" : "New notification";
}
