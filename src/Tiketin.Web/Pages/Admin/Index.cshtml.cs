using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tiketin.Web.Contracts;
using Tiketin.Web.Domain;
using Tiketin.Web.Services;
using Tiketin.Web.Services.Interfaces;

namespace Tiketin.Web.Pages.Admin;

[Authorize(Roles = "Admin")]
public class IndexModel(
    IReportService reportService,
    IReportExporter exporter,
    BusinessCalendar calendar,
    TimeProvider clock) : PageModel
{
    public DateOnly ExportFrom { get; private set; }
    public DateOnly ExportTo { get; private set; }
    public string? ExportError { get; private set; }

    public ReportSummaryResponse Summary { get; private set; } = null!;
    public SlaReportResponse Sla { get; private set; } = null!;
    public IReadOnlyList<TechnicianPerformance> Technicians { get; private set; } = [];
    public IReadOnlyList<TrendPoint> Trends { get; private set; } = [];

    public long ActiveTickets => Summary.ByStatus
        .Where(s => s.Status is "Open" or "InProgress" or "Reopened")
        .Sum(s => s.Count);

    public async Task OnGetAsync(CancellationToken ct)
    {
        var today = calendar.LocalDate(clock.GetUtcNow());
        await LoadAsync(new DateOnly(today.Year, today.Month, 1), today, ct);
    }

    public async Task<IActionResult> OnGetExportAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || from == default || to == default)
            {
                throw new DomainRuleException("Isi tanggal awal dan akhir laporan.");
            }

            var workbook = await exporter.ExportAsync(from, to, ct);
            return File(workbook, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"tiketin-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx");
        }
        catch (DomainRuleException ex)
        {
            ExportError = ex.Message;
            await LoadAsync(from, to, ct);
            return Page();
        }
    }

    private async Task LoadAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        ExportFrom = from;
        ExportTo = to;
        Summary = await reportService.GetSummaryAsync(ct);
        Sla = await reportService.GetSlaReportAsync(ct);
        Technicians = await reportService.GetTechnicianReportAsync(ct);
        Trends = await reportService.GetTrendsAsync(ct);
    }
}
