using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tiketin.Web.Data;

namespace Tiketin.Tests.Integration;

/// <summary>Host set up like the free-tier demo: attachments in the database, 1 MB in total.</summary>
public sealed class DatabaseStorageFactory : TiketinApiFactory
{
    protected override Dictionary<string, string?> Settings => new()
    {
        ["Storage:Provider"] = "Database",
        ["Storage:MaxTotalMegabytes"] = "1"
    };
}

public class ExportAndStorageTests(DatabaseStorageFactory factory) : IClassFixture<DatabaseStorageFactory>
{
    private const string Employee = "andini.puspitasari@tiketin.local";

    [DockerRequiredFact]
    public async Task The_excel_export_lists_the_tickets_of_the_period_as_plain_text()
    {
        const string formula = "=HYPERLINK(\"http://example.com\",\"klik\")";
        await CreateTicketAsync(formula);
        var admin = await factory.ClientForAsync("admin@tiketin.local");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var response = await admin.GetAsync(
            $"/api/v1/reports/export?from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var workbook = new XLWorkbook(await response.Content.ReadAsStreamAsync());
        workbook.Worksheets.Select(w => w.Name).Should().Equal("Tiket", "Per Kategori", "Per Teknisi");
        var title = workbook.Worksheet("Tiket").Column(2).CellsUsed()
            .Single(c => c.GetString().StartsWith("=HYPERLINK"));
        title.HasFormula.Should().BeFalse();

        var empty = await admin.GetAsync("/api/v1/reports/export?from=2020-01-01&to=2020-01-31");
        empty.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [DockerRequiredFact]
    public async Task The_excel_export_refuses_bad_ranges_and_non_admins()
    {
        var admin = await factory.ClientForAsync("admin@tiketin.local");
        var employee = await factory.ClientForAsync(Employee);

        (await admin.GetAsync("/api/v1/reports/export?from=2026-02-01&to=2026-01-01"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.GetAsync("/api/v1/reports/export?from=2020-01-01&to=2026-01-01"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.GetAsync("/api/v1/reports/export"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await employee.GetAsync("/api/v1/reports/export?from=2026-01-01&to=2026-01-02"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [DockerRequiredFact]
    public async Task Attachments_kept_in_the_database_download_unchanged_until_the_quota_is_reached()
    {
        var id = await CreateTicketAsync("Lampiran");
        var client = await factory.ClientForAsync(Employee);
        var bytes = new byte[700 * 1024];
        new Random(1).NextBytes(bytes);

        var uploaded = await UploadAsync(client, id, bytes);
        uploaded.StatusCode.Should().Be(HttpStatusCode.Created);
        var attachmentId = JsonDocument.Parse(await uploaded.Content.ReadAsStringAsync())
            .RootElement.GetProperty("data").GetProperty("id").GetGuid();

        (await client.GetByteArrayAsync($"/api/v1/tickets/{id}/attachments/{attachmentId}"))
            .Should().Equal(bytes);
        (await UploadAsync(client, id, bytes)).StatusCode.Should().Be(HttpStatusCode.BadRequest, "1 MB is the quota");

        // A file that is gone (an old disk path after a redeploy) is a 404, not a crash.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().TicketAttachments
                .Where(a => a.Id == attachmentId)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.StoragePath, "2026/07/hilang.png"));
        }

        (await client.GetAsync($"/api/v1/tickets/{id}/attachments/{attachmentId}"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private async Task<Guid> CreateTicketAsync(string title)
    {
        var client = await factory.ClientForAsync(Employee);
        var response = await client.PostAsJsonAsync("/api/v1/tickets",
            new { title, description = "Uji.", categoryId = 1, priority = 2 });
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync())
            .RootElement.GetProperty("data").GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, Guid ticketId, byte[] bytes)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return client.PostAsync($"/api/v1/tickets/{ticketId}/attachments",
            new MultipartFormDataContent { { file, "file", "foto.png" } });
    }
}
