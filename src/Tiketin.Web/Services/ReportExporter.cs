using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Tiketin.Web.Contracts;
using Tiketin.Web.Data;
using Tiketin.Web.Domain;
using Tiketin.Web.Infrastructure;
using Tiketin.Web.Services.Interfaces;

namespace Tiketin.Web.Services;

public class ReportExporter(AppDbContext db, ISlaService slaService, BusinessCalendar calendar) : IReportExporter
{
    private const int MaxDays = 366;

    private sealed record Row(
        string Number, string Title, string Category, TicketPriority Priority, TicketStatus Status,
        string Reporter, string Department, string? Technician, DateTimeOffset CreatedAt,
        DateTimeOffset? FirstResponseAt, DateTimeOffset? ResolvedAt, short? Rating, SlaComputation Sla);

    public async Task<byte[]> ExportAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        if (to < from)
        {
            throw new DomainRuleException("Tanggal akhir harus sama dengan atau setelah tanggal awal.");
        }

        if (to.DayNumber - from.DayNumber >= MaxDays)
        {
            throw new DomainRuleException("Rentang laporan maksimal satu tahun.");
        }

        var start = calendar.StartOfDay(from);
        var end = calendar.StartOfDay(to.AddDays(1));
        var tickets = await db.Tickets.AsNoTracking()
            .Where(t => t.CreatedAt >= start && t.CreatedAt < end)
            .OrderBy(t => t.CreatedAt)
            .Select(t => new
            {
                t.TicketNumber, t.Title, Category = t.Category.Name, t.Priority, t.Status,
                Reporter = t.Reporter.FullName, t.Reporter.Department,
                Technician = t.Assignee != null ? t.Assignee.FullName : null,
                t.CreatedAt, t.FirstResponseAt, t.ResolvedAt, t.SatisfactionRating,
                t.Category.SlaResponseMinutes, t.Category.SlaResolutionMinutes
            })
            .ToListAsync(ct);

        var rows = tickets
            .Select(t => new Row(
                t.TicketNumber, t.Title, t.Category, t.Priority, t.Status, t.Reporter, t.Department,
                t.Technician, t.CreatedAt, t.FirstResponseAt, t.ResolvedAt, t.SatisfactionRating,
                slaService.Compute(t.CreatedAt, t.FirstResponseAt, t.ResolvedAt,
                    t.SlaResponseMinutes, t.SlaResolutionMinutes)))
            .ToList();

        using var workbook = new XLWorkbook();
        AddTickets(workbook, rows);
        AddSummary(workbook, "Per Kategori", "Kategori", rows.GroupBy(r => r.Category));
        AddSummary(workbook, "Per Teknisi", "Teknisi", rows.GroupBy(r => r.Technician ?? "Belum ditugaskan"));

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private void AddTickets(XLWorkbook workbook, List<Row> rows)
    {
        string[] headers =
        [
            "Nomor", "Judul", "Kategori", "Prioritas", "Status", "Pelapor", "Departemen", "Teknisi",
            $"Dibuat ({calendar.ZoneLabel})", "Respon pertama", "Selesai", "SLA respon", "SLA penyelesaian", "Rating"
        ];
        var sheet = AddSheet(workbook, "Tiket", headers);

        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            // Assigned as values, never formulas, so user text cannot run in Excel.
            XLCellValue[] cells =
            [
                r.Number, r.Title, r.Category, UiText.PriorityLabel(r.Priority), UiText.StatusLabel(r.Status),
                r.Reporter, r.Department, r.Technician ?? "-", Local(r.CreatedAt), Local(r.FirstResponseAt),
                Local(r.ResolvedAt), SlaLabel(r.Sla.Response), SlaLabel(r.Sla.Resolution),
                r.Rating is { } rating ? (XLCellValue)(int)rating : Blank.Value
            ];
            for (var column = 0; column < cells.Length; column++)
            {
                sheet.Cell(i + 2, column + 1).Value = cells[column];
            }
        }

        sheet.Columns(9, 11).Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
        Finish(sheet, headers.Length, rows.Count);
    }

    private static void AddSummary(
        XLWorkbook workbook, string name, string firstHeader, IEnumerable<IGrouping<string, Row>> groups)
    {
        string[] headers =
            [firstHeader, "Jumlah tiket", "Selesai", "SLA respon tercapai", "SLA penyelesaian tercapai", "Rata-rata rating"];
        var sheet = AddSheet(workbook, name, headers);

        var row = 2;
        foreach (var group in groups.OrderByDescending(g => g.Count()).ThenBy(g => g.Key))
        {
            sheet.Cell(row, 1).Value = group.Key;
            sheet.Cell(row, 2).Value = group.Count();
            sheet.Cell(row, 3).Value = group.Count(r => r.ResolvedAt is not null);
            sheet.Cell(row, 4).Value = Rate(group.Select(r => r.Sla.Response));
            sheet.Cell(row, 5).Value = Rate(group.Select(r => r.Sla.Resolution));
            sheet.Cell(row, 6).Value = group.Average(r => (double?)r.Rating) is { } average
                ? (XLCellValue)Math.Round(average, 2)
                : "-";
            row++;
        }

        sheet.Columns(4, 5).Style.NumberFormat.Format = "0.0%";
        Finish(sheet, headers.Length, row - 2);
    }

    private static IXLWorksheet AddSheet(XLWorkbook workbook, string name, string[] headers)
    {
        var sheet = workbook.AddWorksheet(name);
        for (var column = 0; column < headers.Length; column++)
        {
            sheet.Cell(1, column + 1).Value = headers[column];
        }

        sheet.Row(1).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
        return sheet;
    }

    private static void Finish(IXLWorksheet sheet, int columns, int rows)
    {
        sheet.Range(1, 1, rows + 1, columns).SetAutoFilter();
        sheet.Columns(1, columns).AdjustToContents(8.0, 60.0);
    }

    /// <summary>Share of concluded clocks that met their target, like the SLA report.</summary>
    private static XLCellValue Rate(IEnumerable<SlaClock> clocks)
    {
        var concluded = clocks.Where(c => c.Result != SlaResult.Pending).ToList();
        return concluded.Count == 0
            ? "-"
            : (double)concluded.Count(c => c.Result == SlaResult.Met) / concluded.Count;
    }

    private static string SlaLabel(SlaClock clock) => clock.Result switch
    {
        SlaResult.Met => "Tercapai",
        SlaResult.Pending => "Berjalan",
        _ => "Terlampaui"
    };

    private XLCellValue Local(DateTimeOffset? at)
        => at is { } value ? TimeZoneInfo.ConvertTime(value, calendar.Zone).DateTime : Blank.Value;
}
