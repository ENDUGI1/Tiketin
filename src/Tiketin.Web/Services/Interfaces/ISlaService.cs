using Tiketin.Web.Contracts;

namespace Tiketin.Web.Services.Interfaces;

/// <summary>
/// Computes SLA state on read. Nothing is stored: breach status is always derived
/// from timestamps, the category's SLA targets and the working calendar, so it can
/// never go stale. Targets are working minutes: nights, weekends and holidays pause.
/// </summary>
public interface ISlaService
{
    SlaComputation Compute(
        DateTimeOffset createdAt,
        DateTimeOffset? firstResponseAt,
        DateTimeOffset? resolvedAt,
        int slaResponseMinutes,
        int slaResolutionMinutes);
}
