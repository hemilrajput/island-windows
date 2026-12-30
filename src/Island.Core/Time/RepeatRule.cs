using System.Globalization;

namespace Island.Core.Time;

/// <summary>The common part of an iCalendar RRULE. Anything outside it is refused, because a wrong time is worse than none.</summary>
internal sealed class RepeatRule
{
    private enum Unit { Daily, Weekly, Monthly, Yearly }

    /// <summary>Far more than any real calendar needs. Stops a hostile rule from running on.</summary>
    private const int MaximumPeriods = 20_000;

    private Unit _unit;
    private int _interval = 1;
    private int? _count;
    private DateTimeOffset? _until;
    private DateTime? _untilDate;
    private DayOfWeek _weekStart = DayOfWeek.Monday;
    private (int Nth, DayOfWeek Day)[] _days = [];
    private int[] _monthDays = [], _months = [], _positions = [];

    public static RepeatRule? Parse(string text)
    {
        var rule = new RepeatRule();
        bool hasUnit = false;
        foreach (string part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] pair = part.Split('=', 2);
            string value = pair.Length == 2 ? pair[1].Trim().ToUpperInvariant() : "";
            bool known = pair[0].Trim().ToUpperInvariant() switch
            {
                "FREQ" => hasUnit = Enum.TryParse(value, ignoreCase: true, out rule._unit) && !char.IsAsciiDigit(value[0]),
                "INTERVAL" => Number(value, out rule._interval) && rule._interval is > 0 and <= 1000,
                "COUNT" => Number(value, out int count) && count > 0 && (rule._count = count) > 0,
                "UNTIL" => rule.ReadUntil(value),
                "WKST" => Day(value, out rule._weekStart),
                "BYDAY" => List(value, NthDay, out rule._days),
                "BYMONTHDAY" => List(value, v => Number(v, out int n) && Math.Abs(n) is >= 1 and <= 31 ? n : null, out rule._monthDays),
                "BYMONTH" => List(value, v => Number(v, out int n) && n is >= 1 and <= 12 ? n : null, out rule._months),
                "BYSETPOS" => List(value, v => Number(v, out int n) && n != 0 && Math.Abs(n) <= 31 ? n : null, out rule._positions),
                _ => false,
            };
            if (!known)
            {
                return null;
            }
        }

        bool monthly = rule._unit is Unit.Monthly or Unit.Yearly;
        bool supported = hasUnit
            && (monthly || (rule._monthDays.Length == 0 && rule._positions.Length == 0 && rule._days.All(d => d.Nth == 0)))
            && (rule._unit != Unit.Yearly || rule._months.Length > 0 || (rule._days.Length == 0 && rule._monthDays.Length == 0));
        return supported ? rule : null;
    }

    /// <summary>Local start times in order, from just before <paramref name="from"/> until <paramref name="to"/>.</summary>
    public IEnumerable<DateTime> Starts(DateTime first, DateTime from, DateTime to, Func<DateTime, DateTimeOffset> at)
    {
        // Counting has to begin at the first one. Otherwise go straight to the interesting part.
        int period = _count is null ? Math.Max(0, PeriodsUntil(first, from) - 1) : 0, seen = 0;
        for (int steps = 0; steps < MaximumPeriods; steps++, period++)
        {
            if (!TryDates(first, (long)period * _interval, out List<DateTime> dates))
            {
                yield break;
            }

            foreach (DateTime date in dates)
            {
                DateTime start = date + first.TimeOfDay;
                if (start < first)
                {
                    continue;
                }

                if (start > to || start.Date > _untilDate || (_until is { } until && at(start) > until) || ++seen > _count)
                {
                    yield break;
                }

                yield return start;
            }
        }
    }

    private int PeriodsUntil(DateTime first, DateTime from) => from <= first ? 0 : (int)(_unit switch
    {
        Unit.Daily => (from - first).TotalDays,
        Unit.Weekly => (from - first).TotalDays / 7,
        Unit.Monthly => (from.Year - first.Year) * 12 + from.Month - first.Month,
        _ => from.Year - first.Year,
    } / _interval);

    /// <summary>The dates of one day, week, month or year. False past the end of the calendar.</summary>
    private bool TryDates(DateTime first, long step, out List<DateTime> dates)
    {
        dates = [];
        long days = _unit == Unit.Weekly ? step * 7 : step;
        long month = first.Month - 1L + (_unit == Unit.Yearly ? step * 12 : step);
        if (_unit is Unit.Daily or Unit.Weekly ? days > (DateTime.MaxValue - first).TotalDays - 14 : first.Year + month / 12 > 9998)
        {
            return false;
        }

        switch (_unit)
        {
            case Unit.Daily:
                DateTime day = first.Date.AddDays(days);
                if ((_days.Length == 0 || _days.Any(d => d.Day == day.DayOfWeek)) && InMonths(day))
                {
                    dates.Add(day);
                }

                break;
            case Unit.Weekly:
                DateTime week = first.Date.AddDays(-After(_weekStart, first.DayOfWeek) + days);
                IEnumerable<DayOfWeek> weekdays = _days.Length == 0 ? [first.DayOfWeek] : _days.Select(d => d.Day).Distinct();
                dates.AddRange(weekdays.Select(d => week.AddDays(After(_weekStart, d))).Where(InMonths).Order());
                break;
            case Unit.Monthly:
                var one = new DateTime(first.Year + (int)(month / 12), (int)(month % 12) + 1, 1);
                if (InMonths(one))
                {
                    dates.AddRange(InMonth(one, first.Day));
                }

                break;
            default:
                int year = first.Year + (int)step;
                IEnumerable<int> months = _months.Length == 0 ? [first.Month] : _months.Distinct().Order();
                dates.AddRange(months.SelectMany(m => InMonth(new DateTime(year, m, 1), first.Day)));
                break;
        }

        return true;
    }

    private bool InMonths(DateTime day) => _months.Length == 0 || _months.Contains(day.Month);

    /// <summary>A month without the 31st simply has no occurrence, as the standard says.</summary>
    private List<DateTime> InMonth(DateTime month, int defaultDay)
    {
        int length = DateTime.DaysInMonth(month.Year, month.Month);
        int[] wanted = _monthDays.Length > 0 ? _monthDays : _days.Length > 0 ? [] : [defaultDay];
        var dates = new List<DateTime>();
        for (int d = 1; d <= length; d++)
        {
            DateTime day = month.AddDays(d - 1);
            bool number = wanted.Length == 0 || wanted.Contains(d) || wanted.Contains(d - length - 1);
            bool weekday = _days.Length == 0 || _days.Any(w => w.Day == day.DayOfWeek
                && (w.Nth == 0 || w.Nth == (d - 1) / 7 + 1 || w.Nth == -((length - d) / 7 + 1)));
            if (number && weekday)
            {
                dates.Add(day);
            }
        }

        return _positions.Length == 0 ? dates
            : [.. dates.Where((_, i) => _positions.Contains(i + 1) || _positions.Contains(i - dates.Count))];
    }

    private static int After(DayOfWeek start, DayOfWeek day) => ((int)day - (int)start + 7) % 7;

    private bool ReadUntil(string value)
    {
        if (DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date))
        {
            _untilDate = date;
            return true;
        }

        if (DateTime.TryParseExact(value, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
        {
            _until = new DateTimeOffset(date, TimeSpan.Zero);
            return true;
        }

        return false;
    }

    private static (int, DayOfWeek)? NthDay(string value)
    {
        int nth = 0;
        return value.Length >= 2 && Day(value[^2..], out DayOfWeek day)
            && (value.Length == 2 || (Number(value[..^2], out nth) && Math.Abs(nth) is >= 1 and <= 5)) ? (nth, day) : null;
    }

    private static bool Day(string value, out DayOfWeek day)
    {
        int index = Array.IndexOf(["SU", "MO", "TU", "WE", "TH", "FR", "SA"], value);
        day = (DayOfWeek)Math.Max(0, index);
        return index >= 0;
    }

    private static bool Number(string value, out int number) =>
        int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);

    private static bool List<T>(string value, Func<string, T?> read, out T[] items)
        where T : struct
    {
        T?[] all = [.. value.Split(',').Take(64).Select(read)];
        items = [.. all.OfType<T>()];
        return items.Length == all.Length;
    }
}
