using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tiketin.Web.Data;
using Tiketin.Web.Domain;

namespace Tiketin.Tests.Integration;

public class TicketConcurrencyTests(TiketinApiFactory factory) : IClassFixture<TiketinApiFactory>
{
    private const string Employee = "andini.puspitasari@tiketin.local";
    private const string TechnicianA = "bagus.prasetyo@tiketin.local";
    private const string TechnicianB = "dewi.anggraini@tiketin.local";

    [DockerRequiredFact]
    public async Task A_change_based_on_a_stale_version_returns_409_and_changes_nothing()
    {
        var id = await CreateTicketAsync();
        var first = await factory.ClientForAsync(TechnicianA);
        var second = await factory.ClientForAsync(TechnicianB);
        var seenByBoth = (await GetTicketAsync(first, id)).GetProperty("version").GetUInt32();

        (await first.PatchAsJsonAsync($"/api/v1/tickets/{id}/status", new { status = 2, version = seenByBoth }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var stale = await second.PatchAsJsonAsync(
            $"/api/v1/tickets/{id}/priority", new { priority = 1, version = seenByBoth });

        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        stale.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var ticket = await GetTicketAsync(second, id);
        ticket.GetProperty("priority").GetInt32().Should().Be(3);
        ticket.GetProperty("status").GetInt32().Should().Be(2);

        // Retrying with the version just read succeeds.
        (await second.PatchAsJsonAsync($"/api/v1/tickets/{id}/priority",
                new { priority = 1, version = ticket.GetProperty("version").GetUInt32() }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [DockerRequiredFact]
    public async Task Claiming_a_ticket_someone_else_just_claimed_returns_409()
    {
        var id = await CreateTicketAsync();
        var first = await factory.ClientForAsync(TechnicianA);
        var second = await factory.ClientForAsync(TechnicianB);
        var version = (await GetTicketAsync(first, id)).GetProperty("version").GetUInt32();
        var idA = await UserIdAsync(TechnicianA);
        var idB = await UserIdAsync(TechnicianB);

        (await first.PatchAsJsonAsync($"/api/v1/tickets/{id}/assign", new { assigneeId = idA, version }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await second.PatchAsJsonAsync($"/api/v1/tickets/{id}/assign", new { assigneeId = idB, version }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await GetTicketAsync(first, id)).GetProperty("assigneeId").GetGuid().Should().Be(idA);
    }

    [DockerRequiredFact]
    public async Task Overlapping_saves_are_caught_even_without_a_client_version()
    {
        var id = await CreateTicketAsync();
        await using var scopeA = factory.Services.CreateAsyncScope();
        await using var scopeB = factory.Services.CreateAsyncScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<AppDbContext>();
        var dbB = scopeB.ServiceProvider.GetRequiredService<AppDbContext>();
        var a = await dbA.Tickets.SingleAsync(t => t.Id == id);
        var b = await dbB.Tickets.SingleAsync(t => t.Id == id);

        a.Priority = TicketPriority.Low;
        await dbA.SaveChangesAsync();
        b.Status = TicketStatus.InProgress;

        var overlappingSave = () => dbB.SaveChangesAsync();
        await overlappingSave.Should().ThrowAsync<DbUpdateConcurrencyException>();
    }

    [DockerRequiredFact]
    public async Task Comments_are_accepted_and_the_first_staff_reply_stops_the_response_clock_once()
    {
        var id = await CreateTicketAsync();
        var technician = await factory.ClientForAsync(TechnicianA);

        await CommentAsync(technician, id, "Catatan", isInternal: true);
        (await GetTicketAsync(technician, id)).GetProperty("firstResponseAt").ValueKind
            .Should().Be(JsonValueKind.Null);

        await CommentAsync(technician, id, "Sedang kami cek.", isInternal: false);
        var firstResponse = (await GetTicketAsync(technician, id)).GetProperty("firstResponseAt").GetDateTimeOffset();

        await CommentAsync(technician, id, "Sudah kami perbaiki.", isInternal: false);
        var ticket = await GetTicketAsync(technician, id);
        ticket.GetProperty("firstResponseAt").GetDateTimeOffset().Should().Be(firstResponse);
        ticket.GetProperty("comments").GetArrayLength().Should().Be(3);
    }

    [DockerRequiredFact]
    public async Task The_unassigned_filter_counts_only_unassigned_tickets()
    {
        await CreateTicketAsync();
        var claimed = await CreateTicketAsync();
        var technician = await factory.ClientForAsync(TechnicianA);
        await technician.PatchAsJsonAsync($"/api/v1/tickets/{claimed}/assign",
            new { assigneeId = await UserIdAsync(TechnicianA) });

        var page = JsonDocument.Parse(await technician.GetStringAsync(
            "/api/v1/tickets?unassigned=true&pageSize=100")).RootElement;

        var ids = page.GetProperty("data").EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).ToList();
        page.GetProperty("data")[0].GetProperty("version").GetUInt32().Should().BePositive();
        ids.Should().NotBeEmpty().And.NotContain(claimed);
        page.GetProperty("meta").GetProperty("totalItems").GetInt64().Should().Be(ids.Count);
    }

    private async Task<Guid> CreateTicketAsync()
    {
        var client = await factory.ClientForAsync(Employee);
        var response = await client.PostAsJsonAsync("/api/v1/tickets", new
        {
            title = "Printer lantai 2 macet", description = "Kertas tersangkut.", categoryId = 1, priority = 3
        });
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync())
            .RootElement.GetProperty("data").GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> GetTicketAsync(HttpClient client, Guid id)
        => JsonDocument.Parse(await client.GetStringAsync($"/api/v1/tickets/{id}"))
            .RootElement.GetProperty("data");

    private static async Task CommentAsync(HttpClient client, Guid id, string body, bool isInternal)
        => (await client.PostAsJsonAsync($"/api/v1/tickets/{id}/comments", new { body, isInternal }))
            .StatusCode.Should().Be(HttpStatusCode.Created);

    private async Task<Guid> UserIdAsync(string email)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
            .Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
    }
}
