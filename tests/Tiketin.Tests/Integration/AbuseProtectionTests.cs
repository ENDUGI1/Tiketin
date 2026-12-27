using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Tiketin.Web.Domain;

namespace Tiketin.Tests.Integration;

public sealed class StrictLimitsFactory : TiketinApiFactory
{
    protected override Dictionary<string, string?> Settings => new()
    {
        ["RateLimits:LoginPerMinute"] = "12",
        ["RateLimits:ApiPerMinute"] = "5"
    };
}

public class AbuseProtectionTests(StrictLimitsFactory factory) : IClassFixture<StrictLimitsFactory>
{
    // One test: both parts draw on the same per-address login allowance.
    [DockerRequiredFact]
    public async Task Guessing_passwords_locks_the_account_and_floods_are_refused()
    {
        const string email = "pegawai.asli@example.test";
        const string password = "Rahasia123";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var created = await users.CreateAsync(new AppUser
            {
                Id = Guid.NewGuid(), UserName = email, Email = email, FullName = "Pegawai Asli",
                Department = "HR", IsActive = true, CreatedAt = DateTimeOffset.UtcNow
            }, password);
            created.Succeeded.Should().BeTrue();
        }

        var client = await factory.ClientForAsync(email, password); // 1
        for (var i = 0; i < 5; i++) // 2-6
        {
            (await LoginAsync(email, "salah")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        var locked = await LoginAsync(email, password); // 7
        locked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await locked.Content.ReadAsStringAsync()).Should().Contain("terkunci");

        // Public demo accounts cannot be locked by other visitors.
        for (var i = 0; i < 4; i++) // 8-11
        {
            await LoginAsync("admin@tiketin.local", "salah");
        }

        (await LoginAsync("admin@tiketin.local", "Tiketin123!")).StatusCode.Should().Be(HttpStatusCode.OK); // 12

        var refused = await LoginAsync("admin@tiketin.local", "Tiketin123!"); // 13
        refused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        refused.Headers.RetryAfter.Should().NotBeNull();
        refused.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            statuses.Add((await client.GetAsync("/api/v1/tickets")).StatusCode);
        }

        statuses.Take(5).Should().OnlyContain(s => s == HttpStatusCode.OK);
        statuses[5].Should().Be(HttpStatusCode.TooManyRequests);
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password)
        => factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { email, password });
}

public sealed class BehindCloudflareFactory : TiketinApiFactory
{
    protected override Dictionary<string, string?> Settings => new()
    {
        ["RateLimits:LoginPerMinute"] = "3",
        ["ClientIpHeader"] = "CF-Connecting-IP"
    };
}

public class ClientAddressTests(BehindCloudflareFactory factory) : IClassFixture<BehindCloudflareFactory>
{
    [DockerRequiredFact]
    public async Task Each_visitor_has_their_own_limit_whichever_proxy_they_come_through()
    {
        for (var i = 0; i < 3; i++)
        {
            (await SignInAsync("198.51.100.1", proxy: $"10.0.0.{i}")).Should().Be(HttpStatusCode.BadRequest);
        }

        (await SignInAsync("198.51.100.1", proxy: "10.0.0.9")).Should().Be(HttpStatusCode.TooManyRequests);
        (await SignInAsync("198.51.100.2", proxy: "10.0.0.9")).Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task<HttpStatusCode> SignInAsync(string visitor, string proxy)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { })
        };
        request.Headers.Add("CF-Connecting-IP", visitor);
        request.Headers.Add("X-Forwarded-For", $"{visitor}, {proxy}");
        return (await factory.CreateClient().SendAsync(request)).StatusCode;
    }
}
