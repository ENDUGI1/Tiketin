using Microsoft.Extensions.Options;
using Tiketin.Tests.Integration;
using Tiketin.Web.Services;

namespace Tiketin.Tests;

/// <summary>TimeProvider frozen at a fixed instant for deterministic assertions.</summary>
public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

public static class TestCalendar
{
    /// <summary>Monday to Friday, 08:00-17:00 at UTC+8.</summary>
    public static BusinessCalendar Office(params string[] holidays)
        => new(Options.Create(new BusinessHoursOptions { Holidays = holidays }));
}

/// <summary>
/// Skips integration tests on machines with neither Docker (for Testcontainers) nor a
/// Postgres server named in TIKETIN_TEST_POSTGRES.
/// CI always has Docker, so these tests are never skipped there.
/// </summary>
public sealed class DockerRequiredFactAttribute : FactAttribute
{
    public DockerRequiredFactAttribute()
    {
        if (TiketinApiFactory.ExternalServer is null && !DockerDetector.IsAvailable)
        {
            Skip = "Needs Docker, or a Postgres server in TIKETIN_TEST_POSTGRES.";
        }
    }
}

public static class DockerDetector
{
    public static bool IsAvailable { get; } = Detect();

    private static bool Detect()
    {
        if (Environment.GetEnvironmentVariable("DOCKER_HOST") is not null)
        {
            return true;
        }

        return OperatingSystem.IsWindows()
            ? File.Exists(@"\\.\pipe\docker_engine")
            : File.Exists("/var/run/docker.sock");
    }
}
