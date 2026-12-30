using System.Text.Json;
using System.Text.RegularExpressions;

namespace Island.Core.Media;

/// <summary>
/// One release of uBlock Origin Lite, as its own page on GitHub describes it. Island does not contain the program. It
/// downloads it for users who ask for it, and only from there.
/// </summary>
public sealed partial record BlockerRelease(string Version, Uri Package, string Sha256, long Bytes)
{
    /// <summary>Three times what it needs now. More would be something else.</summary>
    public const int MaximumBytes = 32 * 1024 * 1024;

    private const string Project = "uBlockOrigin/uBOL-home";

    public static Uri Latest { get; } = new($"https://api.github.com/repos/{Project}/releases/latest");

    /// <summary>Null unless everything is as expected: the version, the place it comes from, its size and its fingerprint.</summary>
    public static BlockerRelease? Read(ReadOnlyMemory<byte> answer)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(answer);
            JsonElement release = document.RootElement;
            if (Text(release, "tag_name") is not { } version || !IsVersion(version))
            {
                return null;
            }

            string name = $"uBOLite_{version}.edge.zip";
            string address = $"https://github.com/{Project}/releases/download/{version}/{name}";
            foreach (JsonElement asset in release.GetProperty("assets").EnumerateArray())
            {
                if (Text(asset, "name") == name)
                {
                    return Text(asset, "browser_download_url") == address
                        && Text(asset, "digest") is { } digest && Digest().Match(digest) is { Success: true } match
                        && asset.GetProperty("size").TryGetInt64(out long bytes) && bytes is > 0 and <= MaximumBytes
                        ? new BlockerRelease(version, new Uri(address), match.Groups[1].Value.ToUpperInvariant(), bytes) : null;
                }
            }

            return null;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Three numbers. It becomes the name of a folder, so nothing else will do.</summary>
    public static bool IsVersion(string? text) => text is not null && Numbers().IsMatch(text);

    private static string? Text(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    [GeneratedRegex(@"\A[0-9]{4}\.[0-9]{1,4}\.[0-9]{1,4}\z")]
    private static partial Regex Numbers();

    [GeneratedRegex(@"\Asha256:([0-9a-fA-F]{64})\z")]
    private static partial Regex Digest();
}
