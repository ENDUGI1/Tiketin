using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Tiketin.Web.Infrastructure;

/// <summary>Requests allowed per minute and caller. Bound from the RateLimits section.</summary>
public class RateLimitOptions
{
    public const string SectionName = "RateLimits";

    /// <summary>Sign-in attempts and token refreshes, per IP address.</summary>
    public int LoginPerMinute { get; set; } = 20;

    /// <summary>API calls, per user and address.</summary>
    public int ApiPerMinute { get; set; } = 120;

    /// <summary>Submitted forms, per user and address.</summary>
    public int FormPerMinute { get; set; } = 60;
}

public static class RateLimits
{
    public static IServiceCollection AddTiketinRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RateLimitOptions>(configuration.GetSection(RateLimitOptions.SectionName));
        return services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(Partition);
            options.OnRejected = RejectAsync;
        });
    }

    private static RateLimitPartition<string> Partition(HttpContext context)
    {
        var limits = context.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        var path = context.Request.Path;
        var isPost = HttpMethods.IsPost(context.Request.Method);
        var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        if (isPost && (path.StartsWithSegments("/auth/login") || path.StartsWithSegments("/api/v1/auth")))
        {
            return PerMinute($"login:{address}", limits.LoginPerMinute);
        }

        // Demo visitors share accounts, so the address is part of the key.
        var caller = $"{context.User.FindFirstValue(ClaimTypes.NameIdentifier)}@{address}";
        if (path.StartsWithSegments("/api"))
        {
            return PerMinute($"api:{caller}", limits.ApiPerMinute);
        }

        return isPost && !path.StartsWithSegments(TicketHub.Path)
            ? PerMinute($"form:{caller}", limits.FormPerMinute)
            : RateLimitPartition.GetNoLimiter(string.Empty);
    }

    private static RateLimitPartition<string> PerMinute(string key, int permits)
        => RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1)
        });

    private static async ValueTask RejectAsync(
        Microsoft.AspNetCore.RateLimiting.OnRejectedContext rejected, CancellationToken ct)
    {
        const string message = "Terlalu banyak permintaan. Tunggu sebentar, lalu coba lagi.";
        var context = rejected.HttpContext;
        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.Response.Headers.RetryAfter =
                Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        if (context.Request.Path.StartsWithSegments("/api"))
        {
            await context.RequestServices.GetRequiredService<IProblemDetailsService>().TryWriteAsync(
                new ProblemDetailsContext
                {
                    HttpContext = context,
                    ProblemDetails = new ProblemDetails
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "Too many requests",
                        Detail = message
                    }
                });
            return;
        }

        context.Response.ContentType = "text/html; charset=utf-8";
        await context.Response.WriteAsync($"""
            <!DOCTYPE html><html lang="id"><head><meta charset="utf-8" />
            <meta name="viewport" content="width=device-width, initial-scale=1" />
            <title>Terlalu banyak permintaan</title>
            <link rel="stylesheet" href="/css/tokens.css" /><link rel="stylesheet" href="/css/app.css" /></head>
            <body><main class="auth"><div class="auth__card"><p>{message}</p></div></main></body></html>
            """, ct);
    }
}
