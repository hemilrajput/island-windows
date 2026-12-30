using System.Windows.Media;
using Island.Core.Media;
using Island.Windows.Audio;

namespace Island.Desktop;

/// <summary>The one shared media state for every display. Dispatcher-owned and never stored.</summary>
internal sealed class MediaHub(TimeProvider clock)
{
    public event Action? Changed;

    /// <summary>Opens a view of how loud the PC is. Null leaves pictures of sound still.</summary>
    public Func<ISoundMeter>? Meter { get; init; }

    public event Action<MediaCommand, TimeSpan>? Requested;

    /// <summary>YouTube Music and Spotify can be opened in Island.</summary>
    public bool HasPlayers { get; private set; }

    /// <summary>The user lets every display name the song, except mirrored ones.</summary>
    public bool NamesEverywhere { get; private set; }

    public NowPlaying? Current { get; private set; }

    public ImageSource? Artwork { get; private set; }

    public DateTimeOffset Now => clock.GetUtcNow();

    public void Publish(NowPlaying? current, ImageSource? artwork)
    {
        if (Current != current || !ReferenceEquals(Artwork, artwork))
        {
            Current = current;
            Artwork = artwork;
            Changed?.Invoke();
        }
    }

    public void OfferPlayers(bool offered)
    {
        if (HasPlayers != offered)
        {
            HasPlayers = offered;
            Changed?.Invoke();
        }
    }

    public void NameEverywhere(bool named)
    {
        if (NamesEverywhere != named)
        {
            NamesEverywhere = named;
            Changed?.Invoke();
        }
    }

    public void Send(MediaCommand command, TimeSpan position = default) => Requested?.Invoke(command, position);
}
