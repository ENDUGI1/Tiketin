using Tiketin.Web.Data;
using Tiketin.Web.Services;
using Tiketin.Web.Services.Interfaces;

namespace Tiketin.Web.BackgroundJobs;

/// <summary>
/// Keeps demo hosts current (see <see cref="DemoDataSeeder.RefreshAsync"/>). Checks at
/// startup, which on a free tier is every wake-up, then hourly. Idle on real deployments.
/// </summary>
public class DemoRefreshJob(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    IHostEnvironment environment,
    TimeProvider clock,
    BusinessCalendar calendar,
    IRealtimePublisher realtime,
    ILogger<DemoRefreshJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!DbSeeder.IsDemo(configuration, environment.IsDevelopment())
            || configuration.GetValue<bool>("SkipDemoSeed")
            || configuration.GetValue<bool>("SkipSeed"))
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var added = await DemoDataSeeder.RefreshAsync(
                    scope.ServiceProvider.GetRequiredService<AppDbContext>(),
                    scope.ServiceProvider.GetRequiredService<ITicketNumberGenerator>(),
                    calendar, clock.GetUtcNow(), stoppingToken);
                if (added > 0)
                {
                    await realtime.QueueChangedAsync();
                    logger.LogInformation("Demo refresh added {Count} ticket(s)", added);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Demo refresh failed; retrying next interval");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
