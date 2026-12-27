using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Tiketin.Web.Data;
using Tiketin.Web.Domain;
using Tiketin.Web.Infrastructure;
using Tiketin.Web.Services;
using Tiketin.Web.Services.Interfaces;

var builder = WebApplication.CreateBuilder(args);

// --- Data ---
builder.Services.AddDbContext<AppDbContext>(options => options
    .UseNpgsql(ConnectionStringNormalizer.Normalize(builder.Configuration.GetConnectionString("Default")))
    .UseSnakeCaseNamingConvention());

// Keys that protect sign-in cookies and forms. Kept in the database because a restart
// wipes a container's disk, which would sign everyone out and break open forms.
builder.Services.AddDataProtection()
    .SetApplicationName("Tiketin")
    .PersistKeysToDbContext<AppDbContext>();

// --- Identity ---
builder.Services
    .AddIdentity<AppUser, IdentityRole<Guid>>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 8;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequireUppercase = true;
        options.Password.RequireDigit = true;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/auth/login";
    options.AccessDeniedPath = "/auth/denied";
    options.ExpireTimeSpan = TimeSpan.FromHours(10);
    options.SlidingExpiration = true;
});

// --- Authentication: cookie for Razor Pages, JWT bearer for /api ---
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
    ?? throw new InvalidOperationException("Missing Jwt configuration section.");
if (string.IsNullOrWhiteSpace(jwtOptions.SigningKey))
{
    throw new InvalidOperationException("Jwt:SigningKey is not configured.");
}

const string multiScheme = "CookieOrBearer";
builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme = multiScheme;
        options.DefaultAuthenticateScheme = multiScheme;
        options.DefaultChallengeScheme = multiScheme;
    })
    .AddPolicyScheme(multiScheme, "Cookie for pages, Bearer for API", options =>
    {
        options.ForwardDefaultSelector = context =>
            context.Request.Headers.Authorization.ToString().StartsWith("Bearer ")
                ? JwtBearerDefaults.AuthenticationScheme
                : IdentityConstants.ApplicationScheme;
    })
    .AddJwtBearer();

// Validation parameters bind lazily from IOptions<JwtOptions> so signing and
// validation always read the same (final) configuration — including sources a
// test host adds after Program.cs has started executing.
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<Microsoft.Extensions.Options.IOptions<JwtOptions>>((options, jwt) =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Value.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Value.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Value.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build());

// --- MVC / Razor Pages ---
builder.Services.AddControllers();
builder.Services.AddRazorPages();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddSignalR();
builder.Services.AddTiketinRateLimits(builder.Configuration);

// --- Application services ---
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<ITicketService, TicketService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<ITicketNumberGenerator, TicketNumberGenerator>();
builder.Services.AddSingleton<LocalFileStorage>();
builder.Services.AddScoped<DatabaseFileStorage>();
builder.Services.AddScoped<IFileStorage>(services =>
    services.GetRequiredService<IConfiguration>()["Storage:Provider"] == "Database"
        ? services.GetRequiredService<DatabaseFileStorage>()
        : services.GetRequiredService<LocalFileStorage>());
builder.Services.Configure<BusinessHoursOptions>(
    builder.Configuration.GetSection(BusinessHoursOptions.SectionName));
builder.Services.AddSingleton<BusinessCalendar>();
builder.Services.AddSingleton<ISlaService, SlaService>();
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection(SmtpOptions.SectionName));
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.AddScoped<EmailNotifier>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<INotificationInbox, NotificationInbox>();
builder.Services.AddSingleton<IRealtimePublisher, SignalRPublisher>();
builder.Services.AddScoped<IUserDirectory, UserDirectory>();
builder.Services.AddScoped<IKbService, KbService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IReportExporter, ReportExporter>();
builder.Services.AddScoped<IUserAdminService, UserAdminService>();
builder.Services.AddHostedService<Tiketin.Web.BackgroundJobs.AutoCloseResolvedTicketsJob>();
builder.Services.AddHostedService<Tiketin.Web.BackgroundJobs.DemoRefreshJob>();

// --- Swagger ---
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Tiketin API",
        Version = "v1",
        Description = "IT helpdesk ticketing REST API. List responses are wrapped as " +
                      "{ data, meta }; errors follow RFC 7807 ProblemDetails."
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "JWT access token from POST /api/v1/auth/login."
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, xmlFile));
});

var app = builder.Build();

UiText.UseTimeZone(app.Services.GetRequiredService<BusinessCalendar>().Zone);

// TLS terminates at the reverse proxy on PaaS hosts; trust its scheme/IP headers
// so https redirection and secure cookies behave.
var forwardedHeaders = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
// Behind two proxies (Cloudflare, then the host) the last X-Forwarded-For entry is a
// proxy, so visitors would share rate limits. Name a header the outer proxy always sets.
if (app.Configuration["ClientIpHeader"] is { Length: > 0 } clientIpHeader)
{
    forwardedHeaders.ForwardedForHeaderName = clientIpHeader;
}

forwardedHeaders.KnownNetworks.Clear();
forwardedHeaders.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedHeaders);

app.UseExceptionHandler();
app.UseStatusCodePages();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// EnableSwagger opts a production host into the API docs (portfolio deploys).
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("EnableSwagger"))
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/swagger/v1/swagger.json", "Tiketin API v1"));
}

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapRazorPages();
app.MapHub<TicketHub>(TicketHub.Path);

// Migrate + seed on startup (skipped under integration tests, which manage the DB themselves).
if (!app.Configuration.GetValue<bool>("SkipSeed"))
{
    using var scope = app.Services.CreateScope();
    await DbSeeder.SeedAsync(scope.ServiceProvider, app.Environment.IsDevelopment());
}

app.Run();

/// <summary>Exposed for WebApplicationFactory in integration tests.</summary>
public partial class Program;
