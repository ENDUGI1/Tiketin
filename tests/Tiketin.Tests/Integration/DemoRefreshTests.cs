using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tiketin.Web.Data;
using Tiketin.Web.Domain;
using Tiketin.Web.Services;
using Tiketin.Web.Services.Interfaces;

namespace Tiketin.Tests.Integration;

public class DemoRefreshTests(TiketinApiFactory factory) : IClassFixture<TiketinApiFactory>
{
    [DockerRequiredFact]
    public async Task A_demo_left_alone_for_months_becomes_current_without_touching_visitor_tickets()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var numbers = scope.ServiceProvider.GetRequiredService<ITicketNumberGenerator>();
        var reports = scope.ServiceProvider.GetRequiredService<IReportService>();
        var calendar = scope.ServiceProvider.GetRequiredService<BusinessCalendar>();
        var now = DateTimeOffset.UtcNow;
        var seededAt = now.AddDays(-175);

        await DemoDataSeeder.SeedAsync(db, calendar, seededAt);
        var seededIds = await db.Tickets.Select(t => t.Id).ToListAsync();
        var visitorTicket = new Ticket
        {
            Id = Guid.NewGuid(),
            TicketNumber = await numbers.NextAsync(seededAt.AddDays(1)),
            Title = "Tiket buatan pengunjung",
            Description = "Dibuat saat mencoba demo.",
            CategoryId = await db.Categories.Select(c => c.Id).FirstAsync(),
            Priority = TicketPriority.Medium,
            Status = TicketStatus.Open,
            ReporterId = await db.Users.Select(u => u.Id).FirstAsync(),
            CreatedAt = seededAt.AddDays(1)
        };
        db.Tickets.Add(visitorTicket);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Nothing in the 30-day window: "no data", not 0%.
        (await reports.GetSlaReportAsync()).ResponseRate.Should().BeNull();

        var added = await DemoDataSeeder.RefreshAsync(db, numbers, calendar, now);
        db.ChangeTracker.Clear();

        added.Should().Be(68); // 60 days at one a day, six for a busy queue, two fresh ones
        var sla = await reports.GetSlaReportAsync();
        sla.MeasuredTickets.Should().BeGreaterThan(10);
        sla.ResponseRate.Should().NotBeNull();
        (await reports.GetTrendsAsync()).Sum(p => p.Count).Should().BeGreaterThan(10);

        var tickets = await db.Tickets.AsNoTracking().Include(t => t.Events).ToListAsync();
        tickets.Select(t => t.Id).Should().Contain(seededIds, "a refresh never deletes tickets");
        tickets.Single(t => t.Id == visitorTicket.Id).Should().Match<Ticket>(t =>
            t.Status == TicketStatus.Open && t.UpdatedAt == null && t.Events.Count == 0);
        tickets.Where(t => seededIds.Contains(t.Id)).Should().OnlyContain(t =>
            t.Status == TicketStatus.Closed || t.Status == TicketStatus.Resolved);
        tickets.Should().Contain(t => t.Status == TicketStatus.Open && t.CreatedAt > now.AddHours(-1));

        // The generated history must be possible: ordered, and never in the future.
        tickets.SelectMany(t => t.Events).Should().OnlyContain(e => e.CreatedAt <= now);
        tickets.Should().OnlyContain(t =>
            (t.FirstResponseAt == null || t.FirstResponseAt >= t.CreatedAt)
            && (t.ResolvedAt == null || t.ResolvedAt >= t.FirstResponseAt)
            && (t.ClosedAt == null || t.ClosedAt >= t.ResolvedAt));

        (await DemoDataSeeder.RefreshAsync(db, numbers, calendar, now)).Should().Be(0, "the demo is current again");
    }
}
