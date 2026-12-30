using Island.Core.Audio;

namespace Island.Core.Tests.Audio;

public class MicrophoneStatusTests
{
    private static Microphone Laptop(bool muted) => new("laptop", muted, true);

    private static Microphone Headset(bool muted) => new("headset", muted, false);

    [Fact]
    public void Muted_needs_every_microphone_and_no_microphone_is_not_muted()
    {
        var status = new MicrophoneStatus();
        Assert.Null(status.Toggle());
        Assert.False(status.IsAvailable || status.IsMuted);
        status.Observe([Laptop(true), Headset(false)]);
        Assert.False(status.IsMuted);
        status.Observe([Laptop(true), Headset(true)]);
        Assert.True(status.IsMuted);
        status.Observe([]);
        Assert.False(status.IsMuted);
    }

    [Fact]
    public void Muted_is_shown_only_after_windows_confirms_it()
    {
        var status = new MicrophoneStatus();
        status.Observe([Laptop(false)]);
        MicrophoneChange change = status.Toggle()!;
        Assert.True(change.Mute);
        Assert.False(status.IsMuted);
        Assert.Null(status.Observe([Laptop(false)])); // Windows refused.
        Assert.False(status.IsMuted);
    }

    [Fact]
    public void Unmuting_leaves_one_that_was_already_muted_alone()
    {
        var status = new MicrophoneStatus();
        status.Observe([Laptop(false), Headset(true)]);
        Assert.Equal(["laptop"], status.Toggle()!.Ids);
        status.Observe([Laptop(true), Headset(true)]);
        MicrophoneChange change = status.Toggle()!;
        Assert.False(change.Mute);
        Assert.Equal(["laptop"], change.Ids);
    }

    [Fact]
    public void Unmuting_always_reaches_the_microphone_apps_use()
    {
        var status = new MicrophoneStatus();
        status.Observe([Laptop(true), Headset(false)]);
        status.Toggle();
        status.Observe([Laptop(true), Headset(true)]);
        Assert.Equal(["headset", "laptop"], status.Toggle()!.Ids.Order());

        var restarted = new MicrophoneStatus(); // Muted before Island started, so it cannot tell them apart.
        restarted.Observe([Laptop(true), Headset(true)]);
        Assert.Equal(["headset", "laptop"], restarted.Toggle()!.Ids.Order());
    }

    [Fact]
    public void One_connected_while_muted_is_muted_until_someone_unmutes_elsewhere()
    {
        var status = new MicrophoneStatus();
        status.Observe([Laptop(false)]);
        Assert.Null(status.Observe([Laptop(false), Headset(false)])); // Not muted, so left alone.
        status.Observe([Laptop(false)]);
        status.Toggle();
        status.Observe([Laptop(true)]);
        Assert.Equal(["headset"], status.Observe([Laptop(true), Headset(false)])!.Ids);
        Assert.False(status.IsMuted); // Live until Windows confirms.
        status.Observe([Laptop(true), Headset(true)]);

        Assert.Null(status.Observe([Laptop(false), Headset(true)])); // Unmuted in Windows: do not fight it.
        status.Observe([Laptop(false)]);
        Assert.Null(status.Observe([Laptop(false), Headset(false)]));
    }
}
