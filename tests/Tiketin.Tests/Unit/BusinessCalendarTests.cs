using FluentAssertions;
using Tiketin.Web.Services;

namespace Tiketin.Tests.Unit;

public class BusinessCalendarTests
{
    // Office hours: Monday to Friday, 08:00-17:00 at UTC+8.
    private readonly BusinessCalendar _calendar = TestCalendar.Office("08-17", "2026-07-08");

    private static DateTimeOffset At(int month, int day, int hour, int minute = 0)
        => new(2026, month, day, hour, minute, 0, TimeSpan.FromHours(8));

    [Fact]
    public void Time_inside_one_working_day_is_plain_addition()
        => _calendar.AddWorkingMinutes(At(7, 1, 9), 90).Should().Be(At(7, 1, 10, 30));

    [Fact]
    public void A_target_that_ends_at_closing_time_is_due_that_day()
        => _calendar.AddWorkingMinutes(At(7, 1, 16), 60).Should().Be(At(7, 1, 17));

    [Fact]
    public void The_rest_of_a_target_continues_the_next_morning()
        => _calendar.AddWorkingMinutes(At(7, 1, 16, 30), 60).Should().Be(At(7, 2, 8, 30));

    [Fact]
    public void Tickets_from_before_opening_start_counting_at_opening()
        => _calendar.AddWorkingMinutes(At(7, 1, 5), 30).Should().Be(At(7, 1, 8, 30));

    [Fact]
    public void Weekends_do_not_count()
        => _calendar.AddWorkingMinutes(At(7, 3, 16), 120).Should().Be(At(7, 6, 9));

    [Fact]
    public void Yearly_and_one_off_holidays_do_not_count()
    {
        _calendar.AddWorkingMinutes(At(8, 14, 16), 120).Should().Be(At(8, 18, 9)); // Fri, weekend, Mon 17 Aug
        _calendar.AddWorkingMinutes(At(7, 7, 16), 120).Should().Be(At(7, 9, 9)); // Wed 8 Jul is off
    }

    [Fact]
    public void A_target_can_span_several_days()
        => _calendar.AddWorkingMinutes(At(7, 1, 8), 960).Should().Be(At(7, 2, 15)); // 9 h + 7 h

    [Theory]
    [InlineData(1, 8, 0, true)]
    [InlineData(1, 16, 59, true)]
    [InlineData(1, 17, 0, false)]
    [InlineData(1, 7, 59, false)]
    [InlineData(4, 10, 0, false)] // Saturday
    [InlineData(8, 10, 0, false)] // holiday
    public void Working_time_is_open_until_just_before_closing(int day, int hour, int minute, bool expected)
        => _calendar.IsWorkingTime(At(7, day, hour, minute)).Should().Be(expected);
}
