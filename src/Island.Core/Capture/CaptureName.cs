using System.Globalization;

namespace Island.Core.Capture;

public static class CaptureName
{
    /// <summary>A name that sorts by time. The attempt counts up when that name is already taken.</summary>
    public static string For(DateTimeOffset local, int attempt, string extension) => string.Create(
        CultureInfo.InvariantCulture, $"Island {local:yyyy-MM-dd HH.mm.ss}{(attempt > 1 ? $" ({attempt})" : "")}.{extension}");
}
