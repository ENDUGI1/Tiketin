using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using FluentAssertions;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace Tiketin.Tests.Integration;

public class LiveUpdateTests(TiketinApiFactory factory) : IClassFixture<TiketinApiFactory>
{
    private const string Reporter = "andini.puspitasari@tiketin.local";
    private const string OtherEmployee = "fajar.ramadhan@tiketin.local";
    private const string Technician = "bagus.prasetyo@tiketin.local";
    private const string Admin = "admin@tiketin.local";

    [DockerRequiredFact]
    public async Task Staff_hear_about_new_tickets_but_other_employees_do_not()
    {
        await using var staff = await ListenAsync(Technician);
        await using var employee = await ListenAsync(OtherEmployee);

        var id = await CreateTicketAsync();

        (await staff.NextAsync()).Should().Be($"ticketChanged {id}");
        (await employee.HeardNothingAsync()).Should().BeTrue();
    }

    [DockerRequiredFact]
    public async Task A_reporter_hears_public_changes_but_never_internal_notes()
    {
        var id = await CreateTicketAsync();
        await using var reporter = await ListenAsync(Reporter);
        await reporter.Connection.InvokeAsync("WatchTicket", id);
        var technician = await factory.ClientForAsync(Technician);

        await CommentAsync(technician, id, isInternal: true);
        (await reporter.HeardNothingAsync()).Should().BeTrue();

        await CommentAsync(technician, id, isInternal: false);
        var heard = new[] { await reporter.NextAsync(), await reporter.NextAsync() };
        heard.Should().BeEquivalentTo($"notificationAdded /tickets/{id}", $"ticketChanged {id}");

        var inbox = await InboxAsync(Reporter);
        inbox.Where(n => n.GetProperty("ticketId").GetGuid() == id)
            .Should().ContainSingle().Which.GetProperty("type").GetInt32().Should().Be(3);
    }

    [DockerRequiredFact]
    public async Task An_employee_cannot_watch_someone_elses_ticket()
    {
        var id = await CreateTicketAsync();
        await using var other = await ListenAsync(OtherEmployee);

        var watch = () => other.Connection.InvokeAsync("WatchTicket", id);

        await watch.Should().ThrowAsync<HubException>();
    }

    [DockerRequiredFact]
    public async Task The_hub_refuses_anonymous_connections()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.PostAsync("/hubs/tickets/negotiate?negotiateVersion=1", null);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.AbsolutePath.Should().Be("/auth/login");
    }

    [DockerRequiredFact]
    public async Task Assignment_and_resolution_notify_the_right_person_and_can_be_marked_read()
    {
        var id = await CreateTicketAsync();
        var admin = await factory.ClientForAsync(Admin);
        var technicianId = (await CurrentUserIdAsync(Technician)).ToString();

        (await admin.PatchAsJsonAsync($"/api/v1/tickets/{id}/assign", new { assigneeId = technicianId }))
            .EnsureSuccessStatusCode();
        var technician = await factory.ClientForAsync(Technician);
        (await technician.PatchAsJsonAsync($"/api/v1/tickets/{id}/status", new { status = 3 }))
            .EnsureSuccessStatusCode();

        TypesFor(await InboxAsync(Technician), id).Should().Equal(1); // assigned; not told of own resolution
        TypesFor(await InboxAsync(Reporter), id).Should().Equal(2); // resolved
        TypesFor(await InboxAsync(Admin), id).Should().BeEmpty();

        var reporter = await factory.ClientForAsync(Reporter);
        (await UnreadAsync(reporter)).Should().BePositive();
        (await reporter.PostAsync("/api/v1/notifications/read-all", null)).EnsureSuccessStatusCode();
        (await UnreadAsync(reporter)).Should().Be(0);
        (await UnreadAsync(technician)).Should().BePositive("marking read affects only the caller");
    }

    // ---------- helpers ----------

    private async Task<Listener> ListenAsync(string email)
    {
        var client = await factory.ClientForAsync(email);
        var token = client.DefaultRequestHeaders.Authorization!.Parameter!;
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/tickets"), options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling; // the test server has no sockets
                options.Headers.Add("Authorization", new AuthenticationHeaderValue("Bearer", token).ToString());
            })
            .Build();

        var listener = new Listener(connection);
        await connection.StartAsync();
        return listener;
    }

    private sealed class Listener : IAsyncDisposable
    {
        private readonly Channel<string> _messages = Channel.CreateUnbounded<string>();

        public Listener(HubConnection connection)
        {
            Connection = connection;
            connection.On<Guid>("ticketChanged", id => _messages.Writer.TryWrite($"ticketChanged {id}"));
            connection.On<string, string>("notificationAdded",
                (_, url) => _messages.Writer.TryWrite($"notificationAdded {url}"));
        }

        public HubConnection Connection { get; }

        public async Task<string> NextAsync()
            => await _messages.Reader.ReadAsync(new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token);

        public async Task<bool> HeardNothingAsync()
        {
            await Task.Delay(500);
            return !_messages.Reader.TryPeek(out _);
        }

        public ValueTask DisposeAsync() => Connection.DisposeAsync();
    }

    private async Task<Guid> CreateTicketAsync()
    {
        var client = await factory.ClientForAsync(Reporter);
        var response = await client.PostAsJsonAsync("/api/v1/tickets", new
        {
            title = "VPN putus-nyambung", description = "Sejak pagi.", categoryId = 1, priority = 2
        });
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync())
            .RootElement.GetProperty("data").GetProperty("id").GetGuid();
    }

    private static async Task CommentAsync(HttpClient client, Guid id, bool isInternal)
        => (await client.PostAsJsonAsync($"/api/v1/tickets/{id}/comments", new { body = "Kami cek.", isInternal }))
            .EnsureSuccessStatusCode();

    private async Task<List<JsonElement>> InboxAsync(string email)
    {
        var client = await factory.ClientForAsync(email);
        return JsonDocument.Parse(await client.GetStringAsync("/api/v1/notifications?pageSize=100"))
            .RootElement.GetProperty("data").EnumerateArray().ToList();
    }

    private static IEnumerable<int> TypesFor(IEnumerable<JsonElement> inbox, Guid ticketId)
        => inbox.Where(n => n.GetProperty("ticketId").GetGuid() == ticketId)
            .Select(n => n.GetProperty("type").GetInt32());

    private static async Task<int> UnreadAsync(HttpClient client)
        => JsonDocument.Parse(await client.GetStringAsync("/api/v1/notifications/unread-count"))
            .RootElement.GetProperty("data").GetProperty("count").GetInt32();

    private async Task<Guid> CurrentUserIdAsync(string email)
    {
        var client = await factory.ClientForAsync(email);
        var payload = client.DefaultRequestHeaders.Authorization!.Parameter!.Split('.')[1]
            .Replace('-', '+').Replace('_', '/');
        var json = Convert.FromBase64String(payload.PadRight((payload.Length + 3) / 4 * 4, '='));
        var claims = JsonDocument.Parse(json).RootElement;
        return claims.EnumerateObject()
            .Where(c => c.Name is "sub" or "nameid"
                or "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier")
            .Select(c => Guid.Parse(c.Value.GetString()!))
            .First();
    }
}
