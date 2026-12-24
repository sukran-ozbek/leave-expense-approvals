using ClearDesk.Api.Features.Leave;

namespace ClearDesk.Tests.Unit;

public class WorkingDaysTests
{
    private static readonly HashSet<DateOnly> NoHolidays = [];

    [Fact]
    public void Counts_monday_to_friday()
    {
        Assert.Equal(5, WorkingDays.Count(new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 5), false, NoHolidays));
    }

    [Fact]
    public void Skips_the_weekend_in_the_middle()
    {
        // Thursday to Tuesday: Thu, Fri, Mon, Tue.
        Assert.Equal(4, WorkingDays.Count(new DateOnly(2027, 2, 4), new DateOnly(2027, 2, 9), false, NoHolidays));
    }

    [Fact]
    public void A_weekend_alone_costs_nothing()
    {
        Assert.Equal(0, WorkingDays.Count(new DateOnly(2027, 2, 6), new DateOnly(2027, 2, 7), false, NoHolidays));
    }

    [Fact]
    public void Public_holidays_are_free()
    {
        var holidays = HolidayCalendar.Germany(2027).Select(h => h.Date).ToHashSet();
        // Easter week 2027: Good Friday 26 March and Easter Monday 29 March.
        Assert.Equal(8, WorkingDays.Count(new DateOnly(2027, 3, 22), new DateOnly(2027, 4, 2), false, holidays));
    }

    [Fact]
    public void Half_day_is_half()
    {
        Assert.Equal(0.5m, WorkingDays.Count(new DateOnly(2027, 2, 3), new DateOnly(2027, 2, 3), true, NoHolidays));
    }

    [Fact]
    public void Half_day_on_a_saturday_is_still_nothing()
    {
        Assert.Equal(0, WorkingDays.Count(new DateOnly(2027, 2, 6), new DateOnly(2027, 2, 6), true, NoHolidays));
    }

    [Fact]
    public void End_before_start_throws()
    {
        Assert.Throws<ArgumentException>(() => WorkingDays.Count(new DateOnly(2027, 2, 5), new DateOnly(2027, 2, 1), false, NoHolidays));
    }

    [Theory]
    [InlineData(2024, 3, 31)]
    [InlineData(2025, 4, 20)]
    [InlineData(2026, 4, 5)]
    [InlineData(2027, 3, 28)]
    [InlineData(2038, 4, 25)]
    public void Easter_sunday_is_right(int year, int month, int day)
    {
        Assert.Equal(new DateOnly(year, month, day), HolidayCalendar.EasterSunday(year));
    }

    [Fact]
    public void Germany_has_nine_national_holidays()
    {
        var list = HolidayCalendar.Germany(2026).ToList();
        Assert.Equal(9, list.Count);
        Assert.Contains(list, h => h.Date == new DateOnly(2026, 5, 14) && h.Name == "Ascension Day");
        Assert.Contains(list, h => h.Date == new DateOnly(2026, 5, 25) && h.Name == "Whit Monday");
    }
}
