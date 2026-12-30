namespace Island.Desktop;

/// <summary>What is going on with the calendar, in plain words. Names the server at most, never the link.</summary>
internal static class CalendarText
{
    /// <summary>For the card. Null when the events speak for themselves.</summary>
    public static string? OnCard(CalendarState state, bool hasEvents) => state switch
    {
        CalendarState.NoLink => "No calendar yet. Add its link in Settings, under Time.",
        CalendarState.Loading => "Loading your calendar…",
        CalendarState.Unreachable when hasEvents => "Island can't reach your calendar right now, so this may be out of date.",
        CalendarState.Unreachable => "Island can't reach your calendar right now. It will try again.",
        CalendarState.Refused => "Your calendar refused the link. Get a new one and save it in Settings.",
        CalendarState.NotACalendar => "The saved link doesn't lead to a calendar. Check it in Settings.",
        _ => hasEvents ? null : "Nothing in the next 7 days.",
    };

    public static string InSettings(CalendarState state, string? server) => state switch
    {
        CalendarState.NoLink => "Paste the private address (.ics) from your calendar's sharing settings. It works like a password, so Island stores it encrypted and never shows it again.",
        CalendarState.Loading => $"Connecting to {server}…",
        CalendarState.Unreachable => $"{server} can't be reached right now. Island will try again.",
        CalendarState.Refused => $"{server} refused the link. Get a new one from your calendar and save it here.",
        CalendarState.NotACalendar => $"{server} answered, but not with a calendar. Check that you copied the .ics address.",
        _ => $"Connected to {server}.",
    };
}
