using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Tiketin.Tests.Integration;

/// <summary>
/// Boots the real app against a disposable Postgres 16: a container, or a throwaway
/// database on the server in TIKETIN_TEST_POSTGRES. The app runs its own migrations
/// and seeds roles, demo users, and categories on startup.
/// </summary>
public class TiketinApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>Connection string whose user may create databases; null means use Docker.</summary>
    public static string? ExternalServer { get; } =
        Environment.GetEnvironmentVariable("TIKETIN_TEST_POSTGRES") is { Length: > 0 } value ? value : null;

    private readonly string _database = $"tiketin_test_{Guid.NewGuid():N}";

    private string ConnectionString => _postgres is not null
        ? _postgres.GetConnectionString()
        : new NpgsqlConnectionStringBuilder(ExternalServer) { Database = _database }.ConnectionString;

    private readonly PostgreSqlContainer? _postgres = ExternalServer is not null ? null : new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("tiketin_test")
        .WithUsername("tiketin")
        .WithPassword("tiketin")
        .Build();

    /// <summary>Extra configuration for tests that need a differently set up host.</summary>
    protected virtual Dictionary<string, string?> Settings => [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = ConnectionString,
                ["SkipDemoSeed"] = "true",
                ["RateLimits:LoginPerMinute"] = "10000",
                ["RateLimits:ApiPerMinute"] = "10000",
                ["Jwt:SigningKey"] = "integration-test-signing-key-0123456789abcdef"
            });
            config.AddInMemoryCollection(Settings);
        });
    }

    public async Task InitializeAsync()
    {
        if (_postgres is not null)
        {
            await _postgres.StartAsync();
            return;
        }

        await ExecuteOnServerAsync($"CREATE DATABASE {_database}");
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
            return;
        }

        await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS {_database} WITH (FORCE)");
    }

    private static async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ExternalServer);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>HttpClient authenticated as the given seeded user via the JWT login endpoint.</summary>
    public async Task<HttpClient> ClientForAsync(string email, string password = "Tiketin123!")
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<LoginEnvelope>();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", body!.Data.AccessToken);
        return client;
    }

    private sealed record LoginEnvelope(LoginData Data);

    private sealed record LoginData(string AccessToken, int ExpiresInSeconds, string RefreshToken);
}
