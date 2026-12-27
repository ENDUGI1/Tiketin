using Tiketin.Web.Domain;

namespace Tiketin.Web.Infrastructure;

/// <summary>Indonesian display labels for domain enums (UI language is Indonesian).</summary>
public static class UiText
{
    public static string StatusLabel(TicketStatus status) => status switch
    {
        TicketStatus.Open => "Terbuka",
        TicketStatus.InProgress => "Dikerjakan",
        TicketStatus.Resolved => "Selesai",
        TicketStatus.Closed => "Ditutup",
        TicketStatus.Reopened => "Dibuka Ulang",
        _ => status.ToString()
    };

    /// <summary>Label for a status stored by name in the audit trail.</summary>
    public static string StatusLabel(string? name)
        => Enum.TryParse<TicketStatus>(name, out var status) ? StatusLabel(status) : name ?? "-";

    /// <summary>Label for a priority stored by name in the audit trail.</summary>
    public static string PriorityLabel(string? name)
        => Enum.TryParse<TicketPriority>(name, out var priority) ? PriorityLabel(priority) : name ?? "-";

    public static string StatusCss(TicketStatus status) => status switch
    {
        TicketStatus.Open => "status--open",
        TicketStatus.InProgress => "status--inprogress",
        TicketStatus.Resolved => "status--resolved",
        TicketStatus.Closed => "status--closed",
        TicketStatus.Reopened => "status--reopened",
        _ => "status--open"
    };

    public static string PriorityLabel(TicketPriority priority) => priority switch
    {
        TicketPriority.Low => "Rendah",
        TicketPriority.Medium => "Sedang",
        TicketPriority.High => "Tinggi",
        TicketPriority.Critical => "Kritis",
        _ => priority.ToString()
    };

    public static string PriorityCss(TicketPriority priority) => priority switch
    {
        TicketPriority.Critical => "priority priority--critical",
        TicketPriority.High => "priority priority--high",
        _ => "priority"
    };

    public static string EventLabel(TicketEventType type) => type switch
    {
        TicketEventType.Created => "Tiket dibuat",
        TicketEventType.StatusChanged => "Status diubah",
        TicketEventType.Assigned => "Teknisi ditugaskan",
        TicketEventType.PriorityChanged => "Prioritas diubah",
        TicketEventType.Commented => "Komentar ditambahkan",
        TicketEventType.Reopened => "Tiket dibuka ulang",
        _ => type.ToString()
    };

    public static string NotificationLabel(NotificationType type) => type switch
    {
        NotificationType.Assigned => "Tiket ditugaskan ke Anda",
        NotificationType.Resolved => "Tiket Anda selesai",
        NotificationType.Commented => "Komentar baru",
        NotificationType.Reopened => "Tiket dibuka ulang",
        _ => type.ToString()
    };

    private static TimeZoneInfo _zone = TimeZoneInfo.Local;

    /// <summary>Sets the zone timestamps are shown in. Called once at startup.</summary>
    public static void UseTimeZone(TimeZoneInfo zone) => _zone = zone;

    /// <summary>Compact local timestamp, monospace-friendly: 05 Jul 2026 14:03.</summary>
    public static string Timestamp(DateTimeOffset value)
        => TimeZoneInfo.ConvertTime(value, _zone).ToString("dd MMM yyyy HH:mm", Indonesian);

    private static readonly System.Globalization.CultureInfo Indonesian =
        System.Globalization.CultureInfo.GetCultureInfo("id-ID");

    /// <summary>Working hours for display: "Senin-Jumat 08.00-17.00 WITA".</summary>
    public static string WorkingHours(Services.BusinessCalendar calendar)
    {
        var days = Indonesian.DateTimeFormat;
        return $"{days.GetDayName(calendar.FirstDay)}-{days.GetDayName(calendar.LastDay)} " +
               $"{calendar.Open:HH'.'mm}-{calendar.Close:HH'.'mm} {calendar.ZoneLabel}";
    }
}
