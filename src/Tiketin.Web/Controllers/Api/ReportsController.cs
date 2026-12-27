using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Tiketin.Web.Contracts;
using Tiketin.Web.Services.Interfaces;

namespace Tiketin.Web.Controllers.Api;

/// <summary>Operational reports. Admin only; all figures computed on read.</summary>
[ApiController]
[Route("api/v1/reports")]
[Authorize(Roles = "Admin")]
[Produces("application/json")]
public class ReportsController(IReportService reportService, IReportExporter exporter) : ControllerBase
{
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>Excel workbook of tickets created between two local dates (inclusive, up to a year).</summary>
    /// <response code="200">Workbook with ticket, category and technician sheets.</response>
    /// <response code="400">Dates missing, reversed, or more than a year apart.</response>
    /// <response code="401">Not authenticated.</response>
    /// <response code="403">Caller is not an admin.</response>
    [HttpGet("export")]
    [Produces(ExcelContentType, "application/problem+json")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, ExcelContentType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Export(
        [FromQuery, BindRequired] DateOnly from, [FromQuery, BindRequired] DateOnly to, CancellationToken ct)
        => File(await exporter.ExportAsync(from, to, ct), ExcelContentType,
            $"tiketin-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx");

    /// <summary>Ticket totals per status and category, current-month volume, average rating.</summary>
    /// <response code="200">Summary returned.</response>
    /// <response code="401">Not authenticated.</response>
    /// <response code="403">Caller is not an admin.</response>
    [HttpGet("summary")]
    [ProducesResponseType(typeof(ApiResponse<ReportSummaryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ApiResponse<ReportSummaryResponse>>> Summary(CancellationToken ct)
        => Ok(new ApiResponse<ReportSummaryResponse>(await reportService.GetSummaryAsync(ct)));

    /// <summary>SLA response and resolution attainment for tickets created in the last 30 days.</summary>
    /// <response code="200">SLA report returned.</response>
    /// <response code="401">Not authenticated.</response>
    /// <response code="403">Caller is not an admin.</response>
    [HttpGet("sla")]
    [ProducesResponseType(typeof(ApiResponse<SlaReportResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ApiResponse<SlaReportResponse>>> Sla(CancellationToken ct)
        => Ok(new ApiResponse<SlaReportResponse>(await reportService.GetSlaReportAsync(ct)));

    /// <summary>Per-technician resolved count, active load, resolution speed, and average rating.</summary>
    /// <response code="200">Technician report returned.</response>
    /// <response code="401">Not authenticated.</response>
    /// <response code="403">Caller is not an admin.</response>
    [HttpGet("technicians")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<TechnicianPerformance>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TechnicianPerformance>>>> Technicians(CancellationToken ct)
        => Ok(new ApiResponse<IReadOnlyList<TechnicianPerformance>>(await reportService.GetTechnicianReportAsync(ct)));

    /// <summary>Tickets created per day over the last 30 days, zero-filled.</summary>
    /// <response code="200">Trend series returned.</response>
    /// <response code="401">Not authenticated.</response>
    /// <response code="403">Caller is not an admin.</response>
    [HttpGet("trends")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<TrendPoint>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TrendPoint>>>> Trends(CancellationToken ct)
        => Ok(new ApiResponse<IReadOnlyList<TrendPoint>>(await reportService.GetTrendsAsync(ct)));
}
