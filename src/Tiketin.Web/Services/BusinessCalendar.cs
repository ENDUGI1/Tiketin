using System.Globalization;
using Microsoft.Extensions.Options;

namespace Tiketin.Web.Services;

/// <summary>Working hours that SLA clocks run in. Bound from the BusinessHours section.</summary>
public class BusinessHoursOptions
{
    public const string SectionName = "BusinessHours";

    /// <summary>IANA zone; also used to display every timestamp.</summary>
    public string TimeZone { get; set; } = "Asia/Makassar";

    /// <summary>Zone abbreviation shown next to the working hours.</summary>
    public string TimeZoneLabel { get; set; } = "WITA";

    public TimeOnly Open { get; set; } = new(8, 0);
    public TimeOnly Close { get; set; } = new(17, 0);

    /// <summary>First and last working day of the week, e.g. Monday to Friday.</summary>
    public DayOfWeek FirstDay { get; set; } = DayOfWeek.Monday;
    public DayOfWeek LastDay { get; set; } = DayOfWeek.Friday;

    /// <summary>Days off, as "MM-dd" (every year) or "yyyy-MM-dd" (one year).</summary>
    public string[] Holidays { get; set; } = [];
}

/// <summary>Arithmetic on working time. Pure: no clock, no I/O.</summary>
public class BusinessCalendar
{
    private readonly BusinessHoursOptions _options;
    private readonly HashSet<string> _holidays;

    public BusinessCalendar(IOptions<BusinessHoursOptions> options)
    {
        _options = options.Value;
        if (_options.Close <= _options.Open)
        {
            throw new InvalidOperationException("BusinessHours: Close must be later than Open.");
        }

        Zone = TimeZoneInfo.FindSystemTimeZoneById(_options.TimeZone);
        _holidays = _options.Holidays.ToHashSet();
    }

    public TimeZoneInfo Zone { get; }

    public TimeOnly Open => _options.Open;
    public TimeOnly Close => _options.Close;
    public DayOfWeek FirstDay => _options.FirstDay;
    public DayOfWeek LastDay => _options.LastDay;
    public string ZoneLabel => _options.TimeZoneLabel;

    /// <summary>
    /// The moment at which <paramref name="minutes"/> of working time have passed since
    /// <paramref name="start"/>. Time outside working hours does not count.
    /// </summary>
    public DateTimeOffset AddWorkingMinutes(DateTimeOffset start, double minutes)
    {
        var local = TimeZoneInfo.ConvertTime(start, Zone);
        var day = DateOnly.FromDateTime(local.DateTime);
        var remaining = TimeSpan.FromMinutes(minutes);

        // Bounded so that a calendar without working days fails instead of hanging.
        for (var i = 0; i < 3660; i++, day = day.AddDays(1))
        {
            if (!IsWorkingDay(day))
            {
                continue;
            }

            var opens = At(day, _options.Open);
            var closes = At(day, _options.Close);
            var from = start > opens ? start : opens;
            if (from >= closes)
            {
                continue;
            }

            if (remaining <= closes - from)
            {
                return (from + remaining).ToUniversalTime();
            }

            remaining -= closes - from;
        }

        throw new InvalidOperationException("BusinessHours: no working days found.");
    }

    public bool IsWorkingTime(DateTimeOffset at)
    {
        var local = TimeZoneInfo.ConvertTime(at, Zone);
        var time = TimeOnly.FromDateTime(local.DateTime);
        return IsWorkingDay(DateOnly.FromDateTime(local.DateTime))
            && time >= _options.Open && time < _options.Close;
    }

    public bool IsWorkingDay(DateOnly day)
    {
        // Days counted from FirstDay, so a range may wrap around the weekend.
        var offset = ((int)day.DayOfWeek - (int)_options.FirstDay + 7) % 7;
        var length = ((int)_options.LastDay - (int)_options.FirstDay + 7) % 7;
        return offset <= length
            && !_holidays.Contains(day.ToString("MM-dd", CultureInfo.InvariantCulture))
            && !_holidays.Contains(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    /// <summary>Midnight at the start of a local day, as an instant.</summary>
    public DateTimeOffset StartOfDay(DateOnly day) => At(day, TimeOnly.MinValue);

    public DateOnly LocalDate(DateTimeOffset at)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, Zone).DateTime);

    private DateTimeOffset At(DateOnly day, TimeOnly time)
    {
        var local = day.ToDateTime(time);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local)).ToUniversalTime();
    }
}
