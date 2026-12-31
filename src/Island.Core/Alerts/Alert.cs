using Island.Core.Displays;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Core.Time;

namespace Island.Core.Alerts;

/// <summary>Something that may interrupt once. The generic text must never reveal what it is about.</summary>
public abstract record Alert(Guid EventId, DateTimeOffset OccurredAt)
{
    /// <summary>False for a change that only updates the counts.</summary>
    public virtual bool Interrupts => true;

    /// <summary>How long it stays in sight.</summary>
    public virtual TimeSpan Duration => AlertCoordinator.BannerDuration;

    /// <summary>How old it may get before it is no longer worth an interruption.</summary>
    public virtual TimeSpan Freshness => AlertCoordinator.Freshness;

    public abstract string Text(PrivacyLevel privacy);
}

public sealed record TaskAlert(TaskTransition Transition) : Alert(Transition.EventId, Transition.OccurredAt)
{
    public override bool Interrupts => Transition.Alerts;

    /// <summary>A question needs an answer, so there is more time to see it.</summary>
    public override TimeSpan Duration => base.Duration * (Transition.Task.State == TaskState.Waiting ? 2 : 1);

    public override string Text(PrivacyLevel privacy) =>
        privacy == PrivacyLevel.Details ? TaskText.Detailed(Transition.Task) : TaskText.Generic(Transition.Task);
}

/// <summary>
/// A reminder is due or the timer ended, which is when <paramref name="Reminder"/> is null. The time is when it was
/// noticed, because one that passed while the PC slept is still news.
/// </summary>
public sealed record DueAlert(Reminder? Reminder, DateTimeOffset NoticedAt) : Alert(Guid.NewGuid(), NoticedAt)
{
    public override string Text(PrivacyLevel privacy) => Reminder is null ? "Timer finished"
        : privacy == PrivacyLevel.Details ? Reminder.Text : "Reminder";
}

/// <summary>The outcome of something the user just did on one display. The message is the same everywhere, so it holds no details.</summary>
public sealed record NoticeAlert(string Message, bool Succeeded, SurfaceId Surface, DateTimeOffset NoticedAt)
    : Alert(Guid.NewGuid(), NoticedAt)
{
    public override string Text(PrivacyLevel privacy) => Message;
}
