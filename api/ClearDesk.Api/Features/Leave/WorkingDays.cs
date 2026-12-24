namespace ClearDesk.Api.Features.Leave;

/// <summary>Counts the days a leave request actually costs: weekends and public holidays are free.</summary>
public static class WorkingDays
{
    public static bool IsWorkingDay(DateOnly day, IReadOnlySet<DateOnly> holidays) =>
        day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !holidays.Contains(day);

    public static decimal Count(DateOnly start, DateOnly end, bool halfDay, IReadOnlySet<DateOnly> holidays)
    {
        if (end < start)
        {
            throw new ArgumentException("End date is before start date.", nameof(end));
        }

        var days = 0;
        for (var d = start; d <= end; d = d.AddDays(1))
        {
            if (IsWorkingDay(d, holidays))
            {
                days++;
            }
        }

        // A half day is only valid for a single day (the validator enforces it).
        return halfDay && days > 0 ? 0.5m : days;
    }

    /// <summary>Working days in a range, used for the absence rate.</summary>
    public static int CountInRange(DateOnly from, DateOnly to, IReadOnlySet<DateOnly> holidays) =>
        to < from ? 0 : (int)Count(from, to, false, holidays);
}

/// <summary>
/// The national public holidays of Germany, where the demo company sits. Real deployments edit the
/// PublicHolidays table instead; regional days (for example Berlin's 8 March) are left to that table.
/// </summary>
public static class HolidayCalendar
{
    public static IEnumerable<(DateOnly Date, string Name)> Germany(int year)
    {
        var easter = EasterSunday(year);
        yield return (new DateOnly(year, 1, 1), "New Year's Day");
        yield return (easter.AddDays(-2), "Good Friday");
        yield return (easter.AddDays(1), "Easter Monday");
        yield return (new DateOnly(year, 5, 1), "Labour Day");
        yield return (easter.AddDays(39), "Ascension Day");
        yield return (easter.AddDays(50), "Whit Monday");
        yield return (new DateOnly(year, 10, 3), "German Unity Day");
        yield return (new DateOnly(year, 12, 25), "Christmas Day");
        yield return (new DateOnly(year, 12, 26), "Boxing Day");
    }

    /// <summary>Anonymous Gregorian algorithm (Meeus/Jones/Butcher).</summary>
    public static DateOnly EasterSunday(int year)
    {
        var a = year % 19;
        var b = year / 100;
        var c = year % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = ((19 * a) + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + (2 * e) + (2 * i) - h - k) % 7;
        var m = (a + (11 * h) + (22 * l)) / 451;
        var month = (h + l - (7 * m) + 114) / 31;
        var day = ((h + l - (7 * m) + 114) % 31) + 1;
        return new DateOnly(year, month, day);
    }
}
