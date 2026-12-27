namespace Tiketin.Web.Services.Interfaces;

public interface IReportExporter
{
    /// <summary>Excel workbook of tickets created between two local dates, both included.</summary>
    /// <exception cref="Domain.DomainRuleException">Range reversed or longer than a year.</exception>
    Task<byte[]> ExportAsync(DateOnly from, DateOnly to, CancellationToken ct = default);
}
